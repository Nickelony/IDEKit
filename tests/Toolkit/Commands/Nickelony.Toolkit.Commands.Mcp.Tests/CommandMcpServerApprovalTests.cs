using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Pins the approval of a run: the callback decides each command once per session, concurrent calls share a question,
/// and a refusal, a timeout and a fault are answered as <c>Refused</c> with a reason that says a later call asks again.
/// </summary>
[TestClass]
public sealed class CommandMcpServerApprovalTests
{
	private const string Rotate = """{"id":"rooms.rotate","arguments":{"quarterTurns":1}}""";

	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	[TestMethod]
	public async Task RunCommand_TheCallbackAllows_RunsTheCommandAndGivesTheCallbackWhatTheAgentAsked()
	{
		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback();

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1,"rooms":[4]}}""");

		Assert.AreNotEqual(true, result.IsError);
		Assert.AreEqual("""{"rooms":[4]}""", result.Text());
		Assert.AreEqual(1, commands.RotateRuns);

		RecordingApprovalCallback.Ask ask = probe.Single();

		Assert.AreEqual("rooms.rotate", ask.CommandId);
		Assert.AreEqual(1, ask.Arguments!.Value.GetProperty("quarterTurns").GetInt32());
		Assert.IsNotEmpty(ask.ClientName);
	}

	[TestMethod]
	public async Task RunCommand_AnAllowedCommand_IsNotAskedAgainInTheSessionButAnotherCommandIs()
	{
		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback();

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1}}""");
		await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":2}}""");
		await client.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.AreSequenceEqual(["rooms.rotate", "rooms.list"], [.. probe.Asks.Select(ask => ask.CommandId)]);
		Assert.AreEqual(2, commands.RotateRuns);
	}

	[TestMethod]
	public async Task RunCommand_AnAllowedCommand_IsAskedAgainInAnotherSession()
	{
		var probe = new RecordingApprovalCallback();

		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), serverOptions: probe.Options());

		McpClient first = await host.ConnectAsync();
		McpClient second = await host.ConnectAsync();

		await first.CallAsync("run_command", """{"id":"rooms.list"}""");
		await second.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.HasCount(2, probe.Asks);
	}

	[TestMethod]
	public async Task RunCommand_TheCallbackAllowsOnce_RunsTheCommandAndAsksAgainOnTheNextCall()
	{
		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback { DecideWith = _ => CommandMcpApprovalDecision.AllowOnce };

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		CallToolResult first = await client.CallAsync("run_command", Rotate);
		CallToolResult second = await client.CallAsync("run_command", Rotate);

		Assert.AreNotEqual(true, first.IsError);
		Assert.AreNotEqual(true, second.IsError);
		Assert.AreEqual(2, commands.RotateRuns);
		Assert.HasCount(2, probe.Asks);
	}

	[TestMethod]
	public async Task RunCommand_TheCallbackAllowsOnceAndThenForTheSession_StopsAskingAfterTheSecondAnswer()
	{
		var commands = new RecordingMcpCommands();
		int answers = 0;

		var probe = new RecordingApprovalCallback
		{
			DecideWith = _ => ++answers == 1 ? CommandMcpApprovalDecision.AllowOnce : CommandMcpApprovalDecision.AllowForSession,
		};

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		await client.CallAsync("run_command", Rotate);
		await client.CallAsync("run_command", Rotate);
		await client.CallAsync("run_command", Rotate);

		Assert.HasCount(2, probe.Asks);
		Assert.AreEqual(3, commands.RotateRuns);
	}

	[TestMethod]
	public async Task RunCommand_TheCallbackReturnsAnUndefinedDecision_RefusesWithoutRunningAndAsksAgainOnTheNextCall()
	{
		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback { DecideWith = _ => (CommandMcpApprovalDecision)99 };

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		CallToolResult first = await client.CallAsync("run_command", Rotate);
		CallToolResult second = await client.CallAsync("run_command", Rotate);

		Assert.AreEqual(true, first.IsError);
		Assert.StartsWith("Refused: ", first.Text());
		Assert.AreEqual(true, second.IsError);
		Assert.AreEqual(0, commands.RotateRuns);
		Assert.HasCount(2, probe.Asks);
	}

	[TestMethod]
	public void TheDefaultDecision_RefusesAndAnApprovalRequestStartsWithNoClientName()
	{
		CommandDescriptor command = new RecordingMcpCommands().All()[0];

		var unset = new CommandMcpApprovalDecision[1];

		Assert.AreEqual(CommandMcpApprovalDecision.Deny, unset[0]);
		Assert.AreEqual(string.Empty, new CommandMcpApprovalRequest { Command = command }.ClientName);
		Assert.IsNull(new CommandMcpApprovalRequest { Command = command }.Arguments);
	}

	[TestMethod]
	public async Task RunCommand_TheCallbackDenies_AnswersRefusedWithoutRunningAndAsksAgainOnTheNextCall()
	{
		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback { Decide = _ => false };

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		CallToolResult denied = await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1}}""");

		Assert.AreEqual(true, denied.IsError);
		Assert.StartsWith("Refused: ", denied.Text());
		Assert.Contains("The user at the application did not allow the command", denied.Text());
		Assert.Contains("rooms.rotate", denied.Text());
		Assert.Contains("asks again", denied.Text());
		Assert.AreEqual(0, commands.RotateRuns);
		Assert.IsEmpty(host.Ran, "A refused run starts no run.");

		probe.Decide = _ => true;

		CallToolResult allowed = await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1}}""");

		Assert.AreNotEqual(true, allowed.IsError);
		Assert.HasCount(2, probe.Asks);
		Assert.AreEqual(1, commands.RotateRuns);
	}

	[TestMethod]
	public async Task RunCommand_TheCallbackNeverAnswers_AnswersRefusedAtTheBoundAndCancelsTheTokenOfTheCallback()
	{
		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback { NeverAnswers = true };

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options(timeout: TimeSpan.FromMilliseconds(300)));
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", Rotate);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Refused: ", result.Text());
		Assert.Contains("Nobody", result.Text());
		Assert.Contains("A later call asks again", result.Text());
		Assert.AreEqual(0, commands.RotateRuns);

		await TestPolling.UntilAsync(() => probe.Single().Token.IsCancellationRequested, s_timeout);

		// The first dialog never returned, so it still holds the turn and no second dialog opens over it.
		CallToolResult retry = await client.CallAsync("run_command", Rotate);

		Assert.AreEqual(true, retry.IsError);
		Assert.Contains("Nobody", retry.Text());
		Assert.HasCount(1, probe.Asks);
	}

	[TestMethod]
	public async Task RunCommand_TheCallbackThrows_AnswersRefusedAndAsksAgainOnTheNextCall()
	{
		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback { Decide = _ => throw new InvalidOperationException("secret detail") };

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", Rotate);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Refused: ", result.Text());
		Assert.DoesNotContain("secret detail", result.Text());
		Assert.Contains("A later call asks again", result.Text());
		Assert.AreEqual(0, commands.RotateRuns);

		probe.Decide = _ => true;
		await client.CallAsync("run_command", Rotate);

		Assert.HasCount(2, probe.Asks);
		Assert.AreEqual(1, commands.RotateRuns);
	}

	[TestMethod]
	public async Task RunCommand_ConcurrentCallsForOneCommand_ShareOneQuestion()
	{
		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback { Hold = true };

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		Task<CallToolResult> first = client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1}}""");
		await TestPolling.UntilAsync(() => probe.Asks.Count == 1, s_timeout);

		Task<CallToolResult> second = client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":2}}""");
		await Task.Delay(300);

		Assert.HasCount(1, probe.Asks, "The second call waits for the question of the first.");
		Assert.IsFalse(first.IsCompleted);
		Assert.IsFalse(second.IsCompleted);

		probe.Answer(true);

		Assert.AreNotEqual(true, (await first.WaitAsync(s_timeout)).IsError);
		Assert.AreNotEqual(true, (await second.WaitAsync(s_timeout)).IsError);
		Assert.HasCount(1, probe.Asks);
		Assert.AreEqual(2, commands.RotateRuns);
	}

	[TestMethod]
	public async Task RunCommand_ConcurrentCallsWithEqualArguments_ShareAnAllowOnceQuestion()
	{
		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback { HoldEach = true };

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		Task<CallToolResult> first = client.CallAsync("run_command", Rotate);
		await TestPolling.UntilAsync(() => probe.Asks.Count == 1, s_timeout);

		Task<CallToolResult> second = client.CallAsync("run_command", Rotate);
		await Task.Delay(300);

		probe.AnswerNext(CommandMcpApprovalDecision.AllowOnce);

		Assert.AreNotEqual(true, (await first.WaitAsync(s_timeout)).IsError);
		Assert.AreNotEqual(true, (await second.WaitAsync(s_timeout)).IsError);
		Assert.HasCount(1, probe.Asks);
		Assert.AreEqual(2, commands.RotateRuns);
	}

	[TestMethod]
	public async Task RunCommand_ACallWithOtherArgumentsThatJoinedAnAllowOnceQuestion_IsAskedForItself()
	{
		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback { HoldEach = true };

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		Task<CallToolResult> first = client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1}}""");
		await TestPolling.UntilAsync(() => probe.Asks.Count == 1, s_timeout);

		Task<CallToolResult> second = client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":2}}""");
		await Task.Delay(300);

		probe.AnswerNext(CommandMcpApprovalDecision.AllowOnce);

		Assert.AreNotEqual(true, (await first.WaitAsync(s_timeout)).IsError);
		await TestPolling.UntilAsync(() => probe.Asks.Count == 2, s_timeout);

		Assert.IsFalse(second.IsCompleted, "the user saw the arguments of the first call only");
		Assert.AreEqual(1, commands.RotateRuns);
		Assert.AreEqual(2, probe.Asks[1].Arguments!.Value.GetProperty("quarterTurns").GetInt32());

		probe.AnswerNext(CommandMcpApprovalDecision.AllowOnce);

		Assert.AreNotEqual(true, (await second.WaitAsync(s_timeout)).IsError);
		Assert.AreEqual(2, commands.RotateRuns);
	}

	[TestMethod]
	public async Task RunCommand_ConcurrentCallsForOneCommand_ShareARefusal()
	{
		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback { Hold = true };

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		Task<CallToolResult> first = client.CallAsync("run_command", Rotate);
		await TestPolling.UntilAsync(() => probe.Asks.Count == 1, s_timeout);

		Task<CallToolResult> second = client.CallAsync("run_command", Rotate);
		await Task.Delay(300);

		probe.Answer(false);

		Assert.StartsWith("Refused: ", (await first.WaitAsync(s_timeout)).Text());
		Assert.StartsWith("Refused: ", (await second.WaitAsync(s_timeout)).Text());
		Assert.HasCount(1, probe.Asks);
		Assert.AreEqual(0, commands.RotateRuns);
	}

	[TestMethod]
	public async Task RunCommand_TheOnlyCallThatWaitsIsCanceled_CancelsTheQuestionAndAsksAgainNextTime()
	{
		var probe = new RecordingApprovalCallback { Hold = true };

		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), serverOptions: probe.Options());
		await using FakeRawMcpClient session = await FakeRawMcpClient.ConnectAsync(host);

		await session.SendAsync(
			"""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"run_command","arguments":{"id":"rooms.rotate","arguments":{"quarterTurns":1}}}}"""
		);

		await TestPolling.UntilAsync(() => probe.Asks.Count == 1, s_timeout);

		await session.SendAsync(
			$$$"""{"jsonrpc":"2.0","method":"{{{FakeRawMcpClient.CancelMethod}}}","params":{"requestId":2,"reason":"The user interrupted the call."}}"""
		);

		await TestPolling.UntilAsync(() => probe.Single().Token.IsCancellationRequested, s_timeout);

		probe.Hold = false;

		McpClient client = await host.ConnectAsync();
		CallToolResult retry = await client.CallAsync("run_command", Rotate);

		Assert.AreNotEqual(true, retry.IsError);
		Assert.HasCount(2, probe.Asks);
	}

	[TestMethod]
	public async Task ListAndDescribe_NeverAskTheCallback()
	{
		var probe = new RecordingApprovalCallback { Decide = _ => false };

		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), serverOptions: probe.Options());
		McpClient client = await host.ConnectAsync();

		CallToolResult listing = await client.CallAsync("list_commands");
		CallToolResult description = await client.CallAsync("describe_command", """{"id":"rooms.rotate"}""");

		Assert.AreNotEqual(true, listing.IsError);
		Assert.AreNotEqual(true, description.IsError);
		Assert.IsEmpty(probe.Asks);
	}

	[TestMethod]
	public async Task RunCommand_ACommandTheRuleRejectsAndAnInteractiveOne_AreNeverAsked()
	{
		var probe = new RecordingApprovalCallback();

		await using var host = McpTestHost.Start(
			new RecordingMcpCommands().All(),
			isExposed: descriptor => descriptor.Id != "rooms.rotate",
			serverOptions: probe.Options()
		);

		McpClient client = await host.ConnectAsync();

		await client.CallAsync("run_command", Rotate);
		await client.CallAsync("run_command", """{"id":"window.settings"}""");
		await client.CallAsync("run_command", """{"id":"rooms.spin"}""");

		Assert.IsEmpty(probe.Asks);
	}

	[TestMethod]
	public async Task RunCommand_ApproveEveryRun_RunsWithoutAQuestion()
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All(), serverOptions: new CommandMcpServerOptions { ApproveEveryRun = true });
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", Rotate);

		Assert.AreNotEqual(true, result.IsError);
		Assert.AreEqual(1, commands.RotateRuns);
	}

	[TestMethod]
	public async Task RunCommand_ApproveEveryRunWithACallback_StillAsksTheCallback()
	{
		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback { Decide = _ => false };

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options() with { ApproveEveryRun = true });
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", Rotate);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Refused: ", result.Text());
		Assert.AreEqual("rooms.rotate", probe.Single().CommandId);
		Assert.AreEqual(0, commands.RotateRuns);
	}

	[TestMethod]
	public void Options_ApproveEveryRunDefaultsToFalse()
	{
		Assert.IsFalse(CommandMcpServerOptions.Default.ApproveEveryRun);
		Assert.IsFalse(new CommandMcpServerOptions().ApproveEveryRun);
		Assert.IsTrue(new CommandMcpServerOptions { ApproveEveryRun = true }.ApproveEveryRun);
	}

	[TestMethod]
	public async Task ServerInstructions_WithACallback_NameThePolicy()
	{
		var probe = new RecordingApprovalCallback();

		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), serverOptions: probe.Options(timeout: TimeSpan.FromSeconds(90)));
		McpClient client = await host.ConnectAsync();

		Assert.IsNotNull(client.ServerInstructions);
		Assert.Contains("approves", client.ServerInstructions);
		Assert.Contains("The user at the application approves the commands you run", client.ServerInstructions);
		Assert.Contains("90 seconds", client.ServerInstructions);
		Assert.Contains("Refused", client.ServerInstructions);
		Assert.Contains("call it again to ask again", client.ServerInstructions);
		Assert.Contains("never ask", client.ServerInstructions);
	}

	[TestMethod]
	public async Task ServerInstructions_WithoutACallback_SayNothingOfApproval()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), instructions: "Room ids start at 1.");
		McpClient client = await host.ConnectAsync();

		Assert.IsNotNull(client.ServerInstructions);
		Assert.DoesNotContain("approves", client.ServerInstructions);
		Assert.Contains("Room ids start at 1.", client.ServerInstructions);
	}

	[TestMethod]
	public async Task ServerInstructions_WithACallbackAndTheTextOfTheHost_KeepBoth()
	{
		var probe = new RecordingApprovalCallback();

		await using var host = McpTestHost.Start(
			new RecordingMcpCommands().All(),

			serverOptions: probe.Options() with
			{
				Instructions = "Room ids start at 1.",
			}
		);

		McpClient client = await host.ConnectAsync();

		Assert.Contains("approves", client.ServerInstructions!);
		Assert.Contains("Room ids start at 1.", client.ServerInstructions!);
	}

	[TestMethod]
	public void Options_TheDefaultAsksNoOneAndWaitsTwoMinutes()
	{
		Assert.IsNull(CommandMcpServerOptions.Default.ApproveAsync);
		Assert.AreEqual(TimeSpan.FromMinutes(2), CommandMcpServerOptions.Default.ApprovalTimeout);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	[DataRow(100_000)]
	public void Options_ApprovalTimeoutOutsideItsRange_Throws(int seconds) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CommandMcpServerOptions { ApprovalTimeout = TimeSpan.FromSeconds(seconds) });

	[TestMethod]
	public void Options_ApprovalTimeoutOfOneDay_IsAccepted() =>
		Assert.AreEqual(TimeSpan.FromDays(1), new CommandMcpServerOptions { ApprovalTimeout = TimeSpan.FromDays(1) }.ApprovalTimeout);
}
