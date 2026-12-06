using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Pins where the approval callback runs and how often: on the dispatcher thread of the runner,
/// and never twice at once, whatever the number of commands, sessions and abandoned dialogs.
/// </summary>
[TestClass]
public sealed class CommandMcpServerApprovalTurnTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	[TestMethod]
	public async Task Callback_OfARunnerWithADispatcher_StartsOnTheDispatcherThread()
	{
		using var dispatcher = new FakeThreadDispatcher();

		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback();

		await using var host = McpTestHost.Start(
			commands.All(),
			new CommandRunnerOptions { Dispatcher = dispatcher },
			serverOptions: probe.Options()
		);

		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.AreNotEqual(true, result.IsError);

		Assert.AreEqual(
			dispatcher.ThreadId,
			probe.Single().ThreadId,
			"the callback shows a dialog, so it starts where the handlers of the runner start"
		);

		Assert.IsFalse(probe.Single().IsThreadPoolThread);
	}

	[TestMethod]
	public async Task Gate_AQuestionThatTheCallerGaveUpWhileTheDispatcherWasBusy_NeverStartsTheCallback()
	{
		using var dispatcher = new FakeThreadDispatcher();
		using var held = new ManualResetEventSlim();

		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback();
		var runner = new CommandRunner(new CommandCatalog(commands.All()), new CommandRunnerOptions { Dispatcher = dispatcher });

		var gate = new CommandMcpApprovalGate(
			probe.Options(),
			NullLogger.Instance,
			turn: new SemaphoreSlim(1, 1),
			cancellationToken: CancellationToken.None,
			invokeOnHandlerThreadAsync: runner.InvokeOnHandlerThreadAsync
		);

		_ = dispatcher.InvokeAsync(() => held.Wait(s_timeout));

		using var giveUp = new CancellationTokenSource();

		Task<CommandMcpApprovalOutcome> request = gate.RequestAsync(
			commands.All().First(command => command.Id == "rooms.list"),
			arguments: null,
			clientName: "agent",
			progress: null,
			giveUp.Token
		);

		await TestPolling.UntilAsync(() => dispatcher.MarshaledCalls == 2, s_timeout);

		await giveUp.CancelAsync();
		await Assert.ThrowsAsync<OperationCanceledException>(() => request);

		held.Set();
		await dispatcher.InvokeAsync(() => { });

		Assert.IsEmpty(probe.Asks, "The dispatcher skipped the callback of the question that nobody waited for.");
	}

	[TestMethod]
	public async Task Callback_OfARunnerWithoutADispatcher_StartsOnABridgeThread()
	{
		var probe = new RecordingApprovalCallback();

		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		await client.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.IsTrue(probe.Single().IsThreadPoolThread);
	}

	[TestMethod]
	public async Task Callback_ADispatcherThatRefusesWork_AnswersRefusedAndTheNextQuestionStillRuns()
	{
		using var dispatcher = new FakeThreadDispatcher();

		var probe = new RecordingApprovalCallback();

		await using var host = McpTestHost.Start(
			new RecordingMcpCommands().All(),
			new CommandRunnerOptions { Dispatcher = dispatcher },
			serverOptions: probe.Options()
		);

		McpClient client = await host.ConnectAsync();

		dispatcher.RefusesWork = true;

		CallToolResult refused = await client.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.AreEqual(true, refused.IsError);
		Assert.IsEmpty(probe.Asks);

		dispatcher.RefusesWork = false;

		CallToolResult allowed = await client.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.AreNotEqual(true, allowed.IsError, allowed.Text());
		Assert.HasCount(1, probe.Asks);
	}

	[TestMethod]
	public async Task Questions_OfTwoCommandsAtOnce_AreAskedOneAtATimeInTheOrderTheyArrived()
	{
		var probe = new RecordingApprovalCallback { HoldEach = true };

		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		Task<CallToolResult> first = client.CallAsync("run_command", """{"id":"rooms.list"}""");
		await TestPolling.UntilAsync(() => probe.Asks.Count == 1, s_timeout);

		Task<CallToolResult> second = client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1}}""");
		await Task.Delay(300);

		Assert.HasCount(1, probe.Asks, "the second question waits for the dialog of the first");
		Assert.IsFalse(second.IsCompleted);

		probe.AnswerNext(true);
		Assert.AreNotEqual(true, (await first.WaitAsync(s_timeout)).IsError);

		await TestPolling.UntilAsync(() => probe.Asks.Count == 2, s_timeout);
		probe.AnswerNext(true);

		Assert.AreNotEqual(true, (await second.WaitAsync(s_timeout)).IsError);
		Assert.AreSequenceEqual(["rooms.list", "rooms.rotate"], [.. probe.Asks.Select(ask => ask.CommandId)]);
		Assert.AreEqual(1, probe.MaxRunning);
	}

	[TestMethod]
	public async Task Questions_OfTwoSessions_AreAskedOneAtATime()
	{
		var probe = new RecordingApprovalCallback { HoldEach = true };

		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), serverOptions: probe.Options());

		McpClient one = await host.ConnectAsync();
		McpClient other = await host.ConnectAsync();

		Task<CallToolResult> first = one.CallAsync("run_command", """{"id":"rooms.list"}""");
		await TestPolling.UntilAsync(() => probe.Asks.Count == 1, s_timeout);

		Task<CallToolResult> second = other.CallAsync("run_command", """{"id":"rooms.list"}""");
		await Task.Delay(300);

		Assert.HasCount(1, probe.Asks);

		probe.AnswerNext(true);
		await first.WaitAsync(s_timeout);

		await TestPolling.UntilAsync(() => probe.Asks.Count == 2, s_timeout);
		probe.AnswerNext(false);

		Assert.AreEqual(true, (await second.WaitAsync(s_timeout)).IsError);
		Assert.AreEqual(1, probe.MaxRunning);
	}

	[TestMethod]
	public async Task Question_BehindADialogThatIgnoredItsToken_IsRefusedAtTheBoundWithoutAnotherDialog()
	{
		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback { NeverAnswers = true };

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options(timeout: TimeSpan.FromMilliseconds(400)));

		McpClient one = await host.ConnectAsync();
		McpClient other = await host.ConnectAsync();

		CallToolResult first = await one.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.AreEqual(true, first.IsError);
		Assert.Contains("Nobody", first.Text());

		CallToolResult second = await other.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1}}""");

		Assert.AreEqual(true, second.IsError);
		Assert.Contains("Nobody", second.Text());

		Assert.HasCount(1, probe.Asks, "the first dialog is still open, so no second one is shown over it");
		Assert.AreEqual(0, commands.RotateRuns);
		Assert.AreEqual(1, probe.MaxRunning);
	}

	[TestMethod]
	public async Task Question_AfterADialogReturnedLate_IsAskedOnceItIsGone()
	{
		var probe = new RecordingApprovalCallback { HoldEach = true, IgnoresToken = true };

		await using var host = McpTestHost.Start(
			new RecordingMcpCommands().All(),
			serverOptions: probe.Options(timeout: TimeSpan.FromMilliseconds(400))
		);

		McpClient client = await host.ConnectAsync();

		CallToolResult unanswered = await client.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.AreEqual(true, unanswered.IsError);

		// The dialog ignores its token and closes now, so the turn goes back.
		probe.AnswerNext(false);

		Task<CallToolResult> retry = client.CallAsync("run_command", """{"id":"rooms.list"}""");
		await TestPolling.UntilAsync(() => probe.Asks.Count == 2, s_timeout);
		probe.AnswerNext(true);

		Assert.AreNotEqual(true, (await retry.WaitAsync(s_timeout)).IsError);
		Assert.AreEqual(1, probe.MaxRunning);
	}
}
