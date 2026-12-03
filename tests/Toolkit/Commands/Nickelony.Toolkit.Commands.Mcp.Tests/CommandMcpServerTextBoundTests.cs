using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Pins the bound on the text of an answer, and the check of the members that an extra tool declares.
/// </summary>
[TestClass]
public sealed class CommandMcpServerTextBoundTests
{
	private static readonly JsonElement s_closedSchema = JsonDocument
		.Parse("""{"type":"object","properties":{"word":{"type":"string"},"count":{"type":"integer"}},"additionalProperties":false}""")
		.RootElement.Clone();

	private static readonly JsonElement s_openSchema = JsonDocument.Parse("""{"type":"object","additionalProperties":true}""").RootElement.Clone();

	private static CommandDescriptor Text(string id, int length) =>
		CommandDescriptor.Create<string>(id, CommandKind.Query, (_, _) => Task.FromResult(new string('x', length)));

	private static CommandMcpToolDescriptor Tool(string name, JsonElement schema, Func<CommandMcpToolContext, Task<CommandMcpToolResult>> handlerAsync)
	{
		return new(name, description: "An extra tool of the host.", inputSchema: schema, handlerAsync: (request, _) => handlerAsync(request));
	}

	[TestMethod]
	public void MaxTextBytes_DefaultsToOneMebibyte_AcceptsNullAndRejectsZeroAndNegative()
	{
		Assert.AreEqual(1024 * 1024, CommandMcpServerOptions.Default.MaxTextBytes);
		Assert.IsNull(new CommandMcpServerOptions { MaxTextBytes = null }.MaxTextBytes);
		Assert.AreEqual(1, new CommandMcpServerOptions { MaxTextBytes = 1 }.MaxTextBytes);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CommandMcpServerOptions { MaxTextBytes = 0 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CommandMcpServerOptions { MaxTextBytes = -5 });
	}

	[TestMethod]
	public async Task RunCommand_AnAnswerAboveTheBound_IsTooLargeAndNamesTheLimit_AfterTheCommandRan()
	{
		await using var host = McpTestHost.Start(
			[Text("big", 500), Text("small", 5)],
			serverOptions: new CommandMcpServerOptions { MaxTextBytes = 100 }
		);

		McpClient client = await host.ConnectAsync();

		CallToolResult large = await client.CallAsync("run_command", """{"id":"big"}""");
		CallToolResult small = await client.CallAsync("run_command", """{"id":"small"}""");

		Assert.AreEqual(true, large.IsError);
		Assert.StartsWith("TooLarge: ", large.Text());
		Assert.Contains("at most 100 bytes", large.Text());
		Assert.DoesNotContain("xxxxx", large.Text());
		Assert.IsTrue(host.Ran.Any(ran => ran.Request.CommandId == "big"), "the command ran before the answer was withheld");

		Assert.AreNotEqual(true, small.IsError);
		Assert.AreEqual("\"xxxxx\"", small.Text());
	}

	[TestMethod]
	public async Task RunCommand_TheBoundCountsBytesAndNotCharacters()
	{
		var accents = CommandDescriptor.Create<string>("accents", CommandKind.Query, (_, _) => Task.FromResult(new string('é', 60)));

		await using var host = McpTestHost.Start([accents], serverOptions: new CommandMcpServerOptions { MaxTextBytes = 100 });
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"accents"}""");

		Assert.AreEqual(true, result.IsError, "sixty characters of two bytes each, with the quotes, hold 122 bytes");
		Assert.StartsWith("TooLarge: ", result.Text());
	}

	[TestMethod]
	public async Task RunCommand_WithoutABound_SendsALargeAnswer()
	{
		await using var host = McpTestHost.Start([Text("big", 5000)], serverOptions: new CommandMcpServerOptions { MaxTextBytes = null });
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"big"}""");

		Assert.AreNotEqual(true, result.IsError);
		Assert.AreEqual(5002, result.Text().Length);
	}

	[TestMethod]
	public async Task CallTool_AnExtraToolThatAnswersAboveTheBound_IsTooLarge_AndAnErrorOfTheToolIsNotCut()
	{
		var options = new CommandMcpServerOptions
		{
			MaxTextBytes = 50,

			ExtraTools =
			[
				Tool("long_text", s_openSchema, _ => Task.FromResult(new CommandMcpToolResult(new string('y', 200)))),
				Tool("long_error", s_openSchema, _ => Task.FromResult(new CommandMcpToolResult("Failed: " + new string('y', 200), IsError: true))),
			],
		};

		await using var host = McpTestHost.Start([Text("big", 5)], serverOptions: options);
		McpClient client = await host.ConnectAsync();

		CallToolResult tooLarge = await client.CallAsync("long_text");
		CallToolResult error = await client.CallAsync("long_error");

		Assert.AreEqual(true, tooLarge.IsError);
		Assert.StartsWith("TooLarge: ", tooLarge.Text());
		Assert.AreEqual(true, error.IsError);
		Assert.StartsWith("Failed: ", error.Text());
	}

	[TestMethod]
	public async Task CallTool_AnExtraToolWithAClosedSchema_RefusesAMemberItDoesNotDeclareAndNeverCallsTheHandler()
	{
		int calls = 0;

		var options = new CommandMcpServerOptions
		{
			ExtraTools =
			[
				Tool(
					"closed",
					s_closedSchema,

					_ =>
					{
						calls++;
						return Task.FromResult(new CommandMcpToolResult("ran"));
					}
				),
			],
		};

		await using var host = McpTestHost.Start([Text("big", 5)], serverOptions: options);
		McpClient client = await host.ConnectAsync();

		CallToolResult misspelled = await client.CallAsync("closed", """{"wrd":"x","count":2}""");

		Assert.AreEqual(true, misspelled.IsError);
		Assert.StartsWith("InvalidArguments: ", misspelled.Text());
		Assert.Contains("'wrd'", misspelled.Text());
		Assert.Contains("It takes: word, count.", misspelled.Text());
		Assert.AreEqual(0, calls);

		CallToolResult declared = await client.CallAsync("closed", """{"word":"x","count":2}""");

		Assert.AreEqual("ran", declared.Text());
		Assert.AreEqual(1, calls);
	}

	[TestMethod]
	public async Task CallTool_AnExtraToolWithAnOpenSchema_AcceptsAnyMember()
	{
		var options = new CommandMcpServerOptions
		{
			ExtraTools = [Tool("open", s_openSchema, _ => Task.FromResult(new CommandMcpToolResult("ran")))],
		};

		await using var host = McpTestHost.Start([Text("big", 5)], serverOptions: options);
		McpClient client = await host.ConnectAsync();

		Assert.AreEqual("ran", (await client.CallAsync("open", """{"anything":1}""")).Text());
	}
}
