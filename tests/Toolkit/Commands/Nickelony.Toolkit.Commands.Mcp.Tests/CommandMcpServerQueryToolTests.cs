using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Pins the read-only tool: it is listed as read-only, runs a query and refuses everything else before any question.
/// </summary>
[TestClass]
public sealed class CommandMcpServerQueryToolTests
{
	[TestMethod]
	public async Task ListTools_TheQueryTool_IsAnnotatedReadOnlyBesideTheRunToolThatIsNot()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		ListToolsResult tools = await client.ListToolsAsync(new ListToolsRequestParams());

		Assert.AreEqual(true, tools.Tools.Single(tool => tool.Name == "query_command").Annotations?.ReadOnlyHint);
		Assert.AreEqual(false, tools.Tools.Single(tool => tool.Name == "run_command").Annotations?.ReadOnlyHint);
		Assert.AreEqual(false, tools.Tools.Single(tool => tool.Name == "query_command").Annotations?.OpenWorldHint);
	}

	[TestMethod]
	public async Task QueryCommand_AQuery_RunsItAndReturnsTheAnswerOfRunCommand()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult queried = await client.CallAsync("query_command", """{"id":"rooms.list"}""");
		CallToolResult run = await client.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.AreNotEqual(true, queried.IsError);
		Assert.AreEqual("""{"rooms":[1,2,3]}""", queried.Text());
		Assert.AreEqual(run.Text(), queried.Text());
		Assert.HasCount(2, host.Ran);
	}

	[TestMethod]
	public async Task QueryCommand_AnAction_IsRefusedAndTheHandlerNeverStarts()
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("query_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1}}""");

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Refused", result.Text());
		Assert.Contains("run_command", result.Text());
		Assert.AreEqual(0, commands.RotateRuns);
		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	public async Task QueryCommand_AnAction_IsRefusedWithoutAskingThePerson()
	{
		var probe = new RecordingApprovalCallback();

		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("query_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1}}""");

		Assert.StartsWith("Refused", result.Text());
		Assert.IsEmpty(probe.Asks);
	}

	[TestMethod]
	public async Task QueryCommand_AQueryWithAnApprovalCallback_AsksOnceForTheCommand()
	{
		var probe = new RecordingApprovalCallback();

		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		await client.CallAsync("query_command", """{"id":"rooms.list"}""");
		await client.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.AreSequenceEqual(["rooms.list"], [.. probe.Asks.Select(ask => ask.CommandId)]);
	}

	[TestMethod]
	public async Task QueryCommand_AnIdThatDoesNotExist_AnswersNotFoundLikeRunCommand()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		string queried = (await client.CallAsync("query_command", """{"id":"rooms.spin"}""")).Text();
		string run = (await client.CallAsync("run_command", """{"id":"rooms.spin"}""")).Text();

		Assert.AreEqual(run, queried);
		Assert.StartsWith("NotFound", queried);
	}

	[TestMethod]
	public async Task QueryCommand_AQueryTheRuleHides_AnswersNotFound()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), isExposed: command => command.Id != "rooms.list");
		McpClient client = await host.ConnectAsync();

		Assert.StartsWith("NotFound", (await client.CallAsync("query_command", """{"id":"rooms.list"}""")).Text());
	}

	[TestMethod]
	public async Task QueryCommand_AnUnknownKey_NamesThisTool()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("query_command", """{"id":"rooms.list","argument":{}}""");

		Assert.StartsWith("InvalidArguments", result.Text());
		Assert.Contains("'query_command'", result.Text());
	}

	[TestMethod]
	public async Task QueryCommand_APreset_IsRefusedLikeRunCommandRefusesIt()
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("query_command", """{"id":"rooms.rotateClockwise"}""");

		Assert.StartsWith("Refused", result.Text());
		Assert.AreEqual(0, commands.RotateRuns);
	}

	[TestMethod]
	public async Task ServerInstructions_NameTheQueryTool()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		Assert.Contains("query_command", client.ServerInstructions!);
	}
}
