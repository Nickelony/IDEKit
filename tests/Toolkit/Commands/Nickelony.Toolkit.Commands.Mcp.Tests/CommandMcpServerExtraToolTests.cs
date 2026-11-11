using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>Pins the seam that lets a host add a tool to the bridge: what it lists, what its handler may run, and what it refuses.</summary>
[TestClass]
public sealed class CommandMcpServerExtraToolTests
{
	private static readonly JsonElement s_objectSchema = JsonDocument.Parse("""{"type":"object","additionalProperties":true}""").RootElement.Clone();

	private static CommandDescriptor Query(string id, int answer) =>
		CommandDescriptor.Create<int>(id, CommandKind.Query, (_, _) => Task.FromResult(answer));

	private static CommandMcpToolDescriptor Tool(
		string name,
		Func<CommandMcpToolRequest, CancellationToken, Task<CommandMcpToolResult>> callAsync,
		bool isReadOnly = false
	)
	{
		return new(name, description: "An extra tool of the host.", inputSchema: s_objectSchema, callAsync) { IsReadOnly = isReadOnly };
	}

	[TestMethod]
	public async Task ListTools_WithoutAnExtraTool_ListsTheBuiltInToolsOnly()
	{
		await using var host = McpTestHost.Start([Query("a", 1)]);
		McpClient client = await host.ConnectAsync();

		IList<McpClientTool> tools = await client.ListToolsAsync();

		Assert.AreSequenceEqual(["list_commands", "describe_command", "run_command", "query_command"], tools.Select(tool => tool.Name));
	}

	[TestMethod]
	public async Task ListTools_AnExtraTool_FollowsTheBuiltInToolsWithItsDefinition()
	{
		var options = new CommandMcpServerOptions { ExtraTools = [Tool("run_both", (_, _) => Task.FromResult(new CommandMcpToolResult("ok")), isReadOnly: true)] };

		await using var host = McpTestHost.Start([Query("a", 1)], serverOptions: options);
		McpClient client = await host.ConnectAsync();

		IList<McpClientTool> tools = await client.ListToolsAsync();

		Assert.AreEqual("run_both", tools[^1].Name);
		Assert.AreEqual("An extra tool of the host.", tools[^1].Description);
		Assert.AreEqual(true, tools[^1].ProtocolTool.Annotations?.ReadOnlyHint);
		Assert.HasCount(5, tools);
	}

	[TestMethod]
	public async Task CallTool_AnExtraToolThatRunsTwoCommands_ReturnsTheSecondAnswerAndEachRunRaisesRan()
	{
		var options = new CommandMcpServerOptions
		{
			ExtraTools =
			[
				Tool(
					"run_both",

					async (request, cancellationToken) =>
					{
						await request.RunCommandAsync("a", null, cancellationToken);
						return await request.RunCommandAsync("b", null, cancellationToken);
					}
				),
			],
		};

		await using var host = McpTestHost.Start([Query("a", 1), Query("b", 2)], serverOptions: options);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_both");

		Assert.AreNotEqual(true, result.IsError);
		Assert.AreEqual("2", result.Text());
		Assert.AreSequenceEqual(["a", "b"], host.Ran.Select(ran => ran.Request.CommandId));
	}

	[TestMethod]
	public async Task CallTool_TheHandlerReadsTheArgumentsOfTheAgent()
	{
		var options = new CommandMcpServerOptions
		{
			ExtraTools = [Tool("echo", (request, _) => Task.FromResult(new CommandMcpToolResult(request.Arguments.GetProperty("word").GetString()!)))],
		};

		await using var host = McpTestHost.Start([Query("a", 1)], serverOptions: options);
		McpClient client = await host.ConnectAsync();

		Assert.AreEqual("hello", (await client.CallAsync("echo", """{"word":"hello"}""")).Text());
	}

	[TestMethod]
	public async Task CallTool_ACommandTheRuleDoesNotExposeOrAnInteractiveOne_IsNotRunByTheHandler()
	{
		var options = new CommandMcpServerOptions
		{
			ExtraTools =
			[
				Tool("probe",

				async (request, cancellationToken) => new CommandMcpToolResult(
					string.Join(
						"|",
						(await request.RunCommandAsync("hidden", null, cancellationToken)).Text.Split(':')[0],
						(await request.RunCommandAsync("pick", null, cancellationToken)).Text.Split(':')[0],
						string.Join(",", request.GetCommands().Select(command => command.Id))
					)
				)),
			],
		};

		var pick = CommandDescriptor.Create<int>("pick", CommandKind.Interactive, (_, _) => Task.FromResult(3));

		await using var host = McpTestHost.Start([Query("shown", 1), Query("hidden", 2), pick], isExposed: command => command.Id != "hidden", serverOptions: options);
		McpClient client = await host.ConnectAsync();

		Assert.AreEqual("NotFound|Refused|shown", (await client.CallAsync("probe")).Text());
		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	public async Task CallTool_TheHandlerRunsACommandTheHostRefusesToApprove_GetsRefused()
	{
		var options = new CommandMcpServerOptions
		{
			ApproveAsync = (_, _) => Task.FromResult(false),
			ExtraTools = [Tool("run_a", async (request, cancellationToken) => await request.RunCommandAsync("a", null, cancellationToken))],
		};

		await using var host = McpTestHost.Start([Query("a", 1)], serverOptions: options);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_a");

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Refused:", result.Text());
		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	public async Task CallTool_AHandlerThatThrows_AnswersFailed()
	{
		var options = new CommandMcpServerOptions { ExtraTools = [Tool("boom", (_, _) => throw new InvalidOperationException("broke"))] };

		await using var host = McpTestHost.Start([Query("a", 1)], serverOptions: options);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("boom");

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Failed:", result.Text());
	}

	[TestMethod]
	public async Task CallTool_AnErrorResultOfTheHandler_ReachesTheAgentAsAnError()
	{
		var options = new CommandMcpServerOptions { ExtraTools = [Tool("fail", (_, _) => Task.FromResult(new CommandMcpToolResult("Failed: nope", IsError: true)))] };

		await using var host = McpTestHost.Start([Query("a", 1)], serverOptions: options);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("fail");

		Assert.AreEqual(true, result.IsError);
		Assert.AreEqual("Failed: nope", result.Text());
	}

	[TestMethod]
	public void ExtraTools_ADuplicateOrABuiltInName_Throws()
	{
		CommandMcpToolDescriptor first = Tool("same", (_, _) => Task.FromResult(new CommandMcpToolResult("")));

		Assert.ThrowsExactly<ArgumentException>(() => new CommandMcpServerOptions { ExtraTools = [first, first] });
		Assert.ThrowsExactly<ArgumentException>(() => new CommandMcpServerOptions { ExtraTools = [Tool("run_command", (_, _) => Task.FromResult(new CommandMcpToolResult("")))] });
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandMcpServerOptions { ExtraTools = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandMcpServerOptions { ExtraTools = [null!] });
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("has space")]
	[DataRow("dot.name")]
	public void Descriptor_AnInvalidName_Throws(string name) =>
		Assert.ThrowsExactly<ArgumentException>(() => Tool(name, (_, _) => Task.FromResult(new CommandMcpToolResult(""))));

	[TestMethod]
	public void Descriptor_ASchemaThatIsNoObjectOrANullHandler_Throws()
	{
		JsonElement array = JsonDocument.Parse("[]").RootElement;

		Assert.ThrowsExactly<ArgumentException>(() => new CommandMcpToolDescriptor(name: "tool", description: "text", inputSchema: array, callAsync: (_, _) => Task.FromResult(new CommandMcpToolResult(""))));
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandMcpToolDescriptor(name: "tool", description: "text", inputSchema: s_objectSchema, callAsync: null!));
	}
}
