using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Pins the seam that lets a host add a tool to the bridge: what it lists, what its handler may run,
/// and what it refuses.
/// </summary>
[TestClass]
public sealed class CommandMcpServerExtraToolTests
{
	private static readonly JsonElement s_objectSchema = JsonDocument.Parse("""{"type":"object","additionalProperties":true}""").RootElement.Clone();

	private static CommandDescriptor Query(string id, int answer) =>
		CommandDescriptor.Create<int>(id, CommandKind.Query, (_, _) => Task.FromResult(answer));

	private static CommandMcpToolDescriptor Tool(
		string name,
		Func<CommandMcpToolContext, CancellationToken, Task<CommandMcpToolResult>> handlerAsync,
		bool isReadOnly = false
	)
	{
		return new(name, description: "An extra tool of the host.", inputSchema: s_objectSchema, handlerAsync) { IsReadOnly = isReadOnly };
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
		var options = new CommandMcpServerOptions
		{
			ExtraTools = [Tool("run_both", (_, _) => Task.FromResult(new CommandMcpToolResult("ok")), isReadOnly: true)],
		};

		await using var host = McpTestHost.Start([Query("a", 1)], serverOptions: options);
		McpClient client = await host.ConnectAsync();

		IList<McpClientTool> tools = await client.ListToolsAsync();

		Assert.AreEqual("run_both", tools[^1].Name);
		Assert.AreEqual("An extra tool of the host.", tools[^1].Description);
		Assert.AreEqual(true, tools[^1].ProtocolTool.Annotations?.ReadOnlyHint);
		Assert.HasCount(5, tools);
	}

	[TestMethod]
	public async Task CallTool_AnExtraToolThatRunsTwoCommands_ReturnsTheSecondAnswerAndEachRunRaisesCommandRunCompleted()
	{
		var options = new CommandMcpServerOptions
		{
			ExtraTools =
			[
				Tool(
					"run_both",

					async (context, cancellationToken) =>
					{
						await context.RunCommandAsync("a", null, cancellationToken);
						return await context.RunCommandAsync("b", null, cancellationToken);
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
			ExtraTools =
			[
				Tool("echo", (context, _) => Task.FromResult(new CommandMcpToolResult(context.Arguments.GetProperty("word").GetString()!))),
			],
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
				Tool(
					"probe",

					async (context, cancellationToken) =>
						new CommandMcpToolResult(
							string.Join(
								"|",
								(await context.RunCommandAsync("hidden", null, cancellationToken)).Text.Split(':')[0],
								(await context.RunCommandAsync("pick", null, cancellationToken)).Text.Split(':')[0],
								string.Join(",", context.GetCommands().Select(command => command.Id))
							)
						)
				),
			],
		};

		var pick = CommandDescriptor.Create<int>("pick", CommandKind.Interactive, (_, _) => Task.FromResult(3));

		await using var host = McpTestHost.Start(
			[Query("shown", 1), Query("hidden", 2), pick],
			isExposed: command => command.Id != "hidden",
			serverOptions: options
		);

		McpClient client = await host.ConnectAsync();

		Assert.AreEqual("NotFound|Refused|shown", (await client.CallAsync("probe")).Text());
		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	public async Task CallTool_TheHandlerRunsACommandTheHostRefusesToApprove_GetsRefused()
	{
		var options = new CommandMcpServerOptions
		{
			ApproveAsync = (_, _) => Task.FromResult(CommandMcpApprovalDecision.Deny),
			ExtraTools = [Tool("run_a", async (context, cancellationToken) => await context.RunCommandAsync("a", null, cancellationToken))],
		};

		await using var host = McpTestHost.Start([Query("a", 1)], serverOptions: options);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_a");

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Refused:", result.Text());
		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	public async Task EnsureApproved_AnAllowedCommand_ReturnsNullAndTheRunAfterItAsksNothing()
	{
		var probe = new RecordingApprovalCallback();

		CommandMcpServerOptions options = probe.Options() with
		{
			ExtraTools =
			[
				Tool(
					"ensure_then_run",

					async (context, cancellationToken) =>
					{
						CommandMcpToolResult? refusal = await context.EnsureApprovedAsync("a", null, cancellationToken);
						return refusal ?? await context.RunCommandAsync("a", null, cancellationToken);
					}
				),
			],
		};

		await using var host = McpTestHost.Start([Query("a", 1)], serverOptions: options);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("ensure_then_run");

		Assert.AreNotEqual(true, result.IsError);
		Assert.AreEqual("1", result.Text());
		Assert.HasCount(1, probe.Asks);
		Assert.AreEqual("a", probe.Single().CommandId);
	}

	[TestMethod]
	public async Task EnsureApproved_AnAllowOnceThatTheRunDidNotUse_DoesNotCoverALaterRunOfTheSameRequest()
	{
		var probe = new RecordingApprovalCallback { DecideWith = _ => CommandMcpApprovalDecision.AllowOnce };
		bool isExposed = true;

		CommandMcpServerOptions options = probe.Options() with
		{
			ExtraTools =
			[
				Tool(
					"ask_run_run",

					async (context, cancellationToken) =>
					{
						CommandMcpToolResult? refusal = await context.EnsureApprovedAsync("a", null, cancellationToken);

						if (refusal is not null)
							return refusal;

						// The host stops exposing the command after the question, so the first run ends before it uses the allowance.
						isExposed = false;

						CommandMcpToolResult first = await context.RunCommandAsync("a", null, cancellationToken);

						isExposed = true;

						CommandMcpToolResult second = await context.RunCommandAsync("a", null, cancellationToken);

						return new CommandMcpToolResult($"{first.Text.Split(':')[0]}|{second.Text}");
					}
				),
			],
		};

		await using var host = McpTestHost.Start([Query("a", 1)], isExposed: _ => isExposed, serverOptions: options);
		McpClient client = await host.ConnectAsync();

		Assert.AreEqual("NotFound|1", (await client.CallAsync("ask_run_run")).Text());
		Assert.HasCount(2, probe.Asks, "The allowance covered one run, and the run that ended early spent it.");
	}

	[TestMethod]
	public async Task EnsureApproved_ARefusedOrUnknownCommand_ReturnsTheErrorAWouldBeRunAnswers()
	{
		var probe = new RecordingApprovalCallback { Decide = _ => false };

		CommandMcpServerOptions options = probe.Options() with
		{
			ExtraTools =
			[
				Tool(
					"ensure_both",

					async (context, cancellationToken) =>
					{
						CommandMcpToolResult? denied = await context.EnsureApprovedAsync("a", null, cancellationToken);
						CommandMcpToolResult? unknown = await context.EnsureApprovedAsync("missing", null, cancellationToken);
						CommandMcpToolResult? hidden = await context.EnsureApprovedAsync("hidden", null, cancellationToken);

						return new CommandMcpToolResult(
							string.Join("|", denied?.Text.Split(':')[0], unknown?.Text.Split(':')[0], hidden?.Text.Split(':')[0])
						);
					}
				),
			],
		};

		await using var host = McpTestHost.Start(
			[Query("a", 1), Query("hidden", 2)],
			isExposed: command => command.Id != "hidden",
			serverOptions: options
		);

		McpClient client = await host.ConnectAsync();

		Assert.AreEqual("Refused|NotFound|NotFound", (await client.CallAsync("ensure_both")).Text());
		Assert.IsEmpty(host.Ran);
		Assert.HasCount(1, probe.Asks, "A command that does not exist or is hidden raises no question.");
	}

	[TestMethod]
	public async Task EnsureApproved_WhenTheHostAsksNobody_ReturnsNull()
	{
		var options = new CommandMcpServerOptions
		{
			ExtraTools =
			[
				Tool(
					"ensure",

					async (context, cancellationToken) =>
						new CommandMcpToolResult((await context.EnsureApprovedAsync("a", null, cancellationToken) is null).ToString())
				),
			],
		};

		await using var host = McpTestHost.Start([Query("a", 1)], serverOptions: options);
		McpClient client = await host.ConnectAsync();

		Assert.AreEqual("True", (await client.CallAsync("ensure")).Text());
	}

	[TestMethod]
	public async Task CallTool_AnExtraToolThatRunsAnUnapprovedCommand_SendsTheWaitingNoticeToTheClientUntilTheAnswer()
	{
		var probe = new RecordingApprovalCallback { Hold = true };

		CommandMcpServerOptions options = probe.Options() with
		{
			ExtraTools = [Tool("run_a", (context, cancellationToken) => context.RunCommandAsync("a", null, cancellationToken))],
		};

		await using var host = McpTestHost.Start([Query("a", 1)], serverOptions: options);
		await using FakeRawMcpClient session = await FakeRawMcpClient.ConnectAsync(host);

		await session.SendCallWithProgressAsync(requestId: 2, "run_a", "a");

		FakeRawMcpClient.ProgressMessage notice = await session.ReadProgressAsync();

		Assert.Contains("Waiting for the user", notice.Message!);
		Assert.Contains("'a'", notice.Message!);

		probe.Answer(true);

		FakeRawMcpClient.AnswerMessage answer = await session.ReadAnswerAsync(requestId: 2);

		Assert.IsFalse(answer.IsError);
		Assert.AreEqual("1", answer.Text);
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
		var options = new CommandMcpServerOptions
		{
			ExtraTools = [Tool("fail", (_, _) => Task.FromResult(new CommandMcpToolResult("Failed: nope", IsError: true)))],
		};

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

		Assert.ThrowsExactly<ArgumentException>(() =>
			new CommandMcpServerOptions { ExtraTools = [Tool("run_command", (_, _) => Task.FromResult(new CommandMcpToolResult("")))] }
		);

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

		Assert.ThrowsExactly<ArgumentException>(() =>
			new CommandMcpToolDescriptor(
				name: "tool",
				description: "text",
				inputSchema: array,
				handlerAsync: (_, _) => Task.FromResult(new CommandMcpToolResult(""))
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new CommandMcpToolDescriptor(name: "tool", description: "text", inputSchema: s_objectSchema, handlerAsync: null!)
		);
	}
}
