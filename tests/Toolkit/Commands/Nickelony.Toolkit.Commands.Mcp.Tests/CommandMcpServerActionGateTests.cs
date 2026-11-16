using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Pins the turn of the actions: one command that changes state runs at a time across all sessions, and a query runs
/// beside it.
/// </summary>
[TestClass]
public sealed class CommandMcpServerActionGateTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	// A wait with no event to observe: the second action must not start while the first holds the turn, and a start that never comes cannot be awaited.
	private static readonly TimeSpan s_quiet = TimeSpan.FromMilliseconds(400);

	[TestMethod]
	[DataRow(true, DisplayName = "two calls of one session")]
	[DataRow(false, DisplayName = "one call from each of two sessions")]
	public async Task RunCommand_TwoActionsSentWithoutWaiting_NeverOverlap(bool sameSession)
	{
		using var dispatcher = new FakeThreadDispatcher();
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All(), new CommandRunnerOptions { Dispatcher = dispatcher });

		McpClient first = await host.ConnectAsync();
		McpClient second = sameSession ? first : await host.ConnectAsync();

		Task<CallToolResult> a = first.CallAsync("run_command", """{"id":"test.hold"}""");

		await TestPolling.UntilAsync(() => commands.HoldStarts == 1, s_timeout);

		Task<CallToolResult> b = second.CallAsync("run_command", """{"id":"test.hold"}""");

		await Task.Delay(s_quiet);

		Assert.AreEqual(1, commands.HoldStarts, "The second action waits for the first, though a one-thread dispatcher could start both.");
		Assert.IsFalse(b.IsCompleted);

		commands.ReleaseHold();

		await a.WaitAsync(s_timeout);
		await TestPolling.UntilAsync(() => commands.HoldStarts == 2, s_timeout);

		commands.ReleaseHold();
		CallToolResult result = await b.WaitAsync(s_timeout);

		Assert.AreEqual("""{"rooms":[5]}""", result.Text());
		Assert.AreEqual(1, commands.HoldMaxActive, "No two actions were inside their handlers at the same moment.");
		Assert.HasCount(2, host.Ran);
	}

	[TestMethod]
	public async Task RunCommand_AQuery_RunsWhileAnActionHoldsTheTurn()
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All());
		McpClient client = await host.ConnectAsync();

		Task<CallToolResult> action = client.CallAsync("run_command", """{"id":"test.hold"}""");

		await TestPolling.UntilAsync(() => commands.HoldStarts == 1, s_timeout);

		CallToolResult query = await client.CallAsync("run_command", """{"id":"rooms.list"}""").WaitAsync(s_timeout);
		CallToolResult listing = await client.CallAsync("list_commands").WaitAsync(s_timeout);
		CallToolResult described = await client.CallAsync("describe_command", """{"id":"test.hold"}""").WaitAsync(s_timeout);

		Assert.AreEqual("""{"rooms":[1,2,3]}""", query.Text());
		Assert.AreNotEqual(true, listing.IsError);
		Assert.AreNotEqual(true, described.IsError);
		Assert.IsFalse(action.IsCompleted);

		commands.ReleaseHold();
		await action.WaitAsync(s_timeout);
	}

	[TestMethod]
	public async Task RunCommand_AnActionThatFails_ReleasesTheTurnForTheNext()
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All());
		McpClient client = await host.ConnectAsync();

		CallToolResult failed = await client.CallAsync("run_command", """{"id":"test.throw"}""").WaitAsync(s_timeout);

		CallToolResult rejected = await client
			.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":"x"}}""")
			.WaitAsync(s_timeout);

		CallToolResult next = await client.CallAsync("run_command", """{"id":"test.nothing"}""").WaitAsync(s_timeout);

		Assert.AreEqual(true, failed.IsError);
		Assert.AreEqual(true, rejected.IsError);
		Assert.AreEqual("Completed.", next.Text());
	}

	[TestMethod]
	public async Task CallTool_ACallCanceledWhileItWaitsForTheTurn_AnswersCanceledAndLeavesTheTurnToTheRunningAction()
	{
		var commands = new RecordingMcpCommands();
		var runner = new CommandRunner(new CommandCatalog(commands.All()));

		using var tools = new CommandMcpToolSet(runner, isExposed: _ => true, options: CommandMcpServerOptions.Default, logger: NullLogger.Instance);

		Task<CallToolResult> holder = RunAsync(tools, "test.hold", CancellationToken.None);

		await TestPolling.UntilAsync(() => commands.HoldStarts == 1, s_timeout);

		using var cancellation = new CancellationTokenSource();
		Task<CallToolResult> waiting = RunAsync(tools, "test.hold", cancellation.Token);

		await Task.Delay(s_quiet);
		await cancellation.CancelAsync();

		CallToolResult canceled = await waiting.WaitAsync(s_timeout);

		Assert.AreEqual(true, canceled.IsError);
		Assert.StartsWith("Canceled: ", canceled.Text());
		Assert.AreEqual(1, commands.HoldStarts, "The canceled call never started its handler.");
		Assert.IsFalse(holder.IsCompleted, "The running action keeps the turn.");

		commands.ReleaseHold();
		CallToolResult done = await holder.WaitAsync(s_timeout);

		Assert.AreNotEqual(true, done.IsError);

		// The turn is free again, and the canceled call did not leave it held.
		Task<CallToolResult> after = RunAsync(tools, "test.hold", CancellationToken.None);

		await TestPolling.UntilAsync(() => commands.HoldStarts == 2, s_timeout);
		commands.ReleaseHold();
		await after.WaitAsync(s_timeout);
	}

	[TestMethod]
	public async Task CallTool_ACallThatWaitsForTheTurn_SendsAWaitingNoticeAtEachIntervalUntilItRuns()
	{
		var commands = new RecordingMcpCommands();
		var runner = new CommandRunner(new CommandCatalog(commands.All()));

		using var tools = new CommandMcpToolSet(
			runner,
			isExposed: _ => true,
			options: CommandMcpServerOptions.Default,
			logger: NullLogger.Instance,
			noticeInterval: TimeSpan.FromMilliseconds(20)
		);

		Task<CallToolResult> holder = RunAsync(tools, "test.hold", CancellationToken.None);

		await TestPolling.UntilAsync(() => commands.HoldStarts == 1, s_timeout);

		var notices = new RecordingCommandProgress();
		Task<CallToolResult> waiting = RunAsync(tools, id: "test.hold", cancellationToken: CancellationToken.None, progress: notices);

		await notices.WaitForAsync(3, s_timeout);

		Assert.IsTrue(notices.Messages.All(message => message == "Waiting for another action to finish before 'test.hold' can run."));
		Assert.IsFalse(waiting.IsCompleted);

		commands.ReleaseHold();

		await holder.WaitAsync(s_timeout);
		await TestPolling.UntilAsync(() => commands.HoldStarts == 2, s_timeout);

		int after = notices.Count;
		await Task.Delay(150);

		Assert.AreEqual(after, notices.Count, "no notice follows the start of the action");

		commands.ReleaseHold();
		await waiting.WaitAsync(s_timeout);
	}

	[TestMethod]
	public async Task CallTool_ACallThatDoesNotWaitForTheTurn_SendsNoNotice()
	{
		var commands = new RecordingMcpCommands();
		var runner = new CommandRunner(new CommandCatalog(commands.All()));

		using var tools = new CommandMcpToolSet(
			runner,
			isExposed: _ => true,
			options: CommandMcpServerOptions.Default,
			logger: NullLogger.Instance,
			noticeInterval: TimeSpan.FromMilliseconds(20)
		);

		var notices = new RecordingCommandProgress();

		await RunAsync(tools, id: "test.nothing", cancellationToken: CancellationToken.None, progress: notices);

		Assert.AreEqual(0, notices.Count);
	}

	private static async Task<CallToolResult> RunAsync(
		CommandMcpToolSet tools,
		string id,
		CancellationToken cancellationToken,
		IProgress<CommandProgress>? progress = null
	)
	{
		using var document = JsonDocument.Parse($$"""{"id":"{{id}}"}""");

		var request = new CallToolRequestParams
		{
			Name = "run_command",
			Arguments = document.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.Clone()),
		};

		var approvals = new CommandMcpApprovalGate(
			options: CommandMcpServerOptions.Default,
			logger: Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
			turn: new SemaphoreSlim(1, 1),
			cancellationToken: CancellationToken.None
		);

		return await tools.CallToolAsync(request, approvals, clientName: string.Empty, progress, cancellationToken);
	}
}
