using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// Pins what a refusal costs an agent that retries: the same command in the same session is answered <c>Refused</c>
/// without a question until the cooldown has passed, and only a refusal starts it.
/// </summary>
[TestClass]
public sealed class CommandMcpServerRefusalCooldownTests
{
	private static readonly TimeSpan s_cooldown = TimeSpan.FromSeconds(30);

	private static CommandMcpApprovalGate CreateGate(RecordingApprovalCallback callback, FakeTimeProvider time, TimeSpan? cooldown = null)
	{
		return new(
			options: callback.Options(refusalCooldown: cooldown ?? s_cooldown),
			logger: Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
			turn: new SemaphoreSlim(1, 1),
			cancellationToken: CancellationToken.None,
			timeProvider: time
		);
	}

	private static Task<CommandMcpApprovalOutcome> AskAsync(CommandMcpApprovalGate gate, string id = "rooms.list")
	{
		return gate.RequestAsync(
			command: CommandDescriptor.Create<int>(id, CommandKind.Query, (_, _) => Task.FromResult(1)),
			arguments: null,
			clientName: "test",
			progress: null,
			cancellationToken: CancellationToken.None
		);
	}

	[TestMethod]
	public void RefusalCooldown_DefaultsToThirtySecondsAndRejectsANegativeOrLongValue()
	{
		Assert.AreEqual(s_cooldown, CommandMcpServerOptions.Default.RefusalCooldown);
		Assert.AreEqual(TimeSpan.Zero, new CommandMcpServerOptions { RefusalCooldown = TimeSpan.Zero }.RefusalCooldown);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CommandMcpServerOptions { RefusalCooldown = TimeSpan.FromSeconds(-1) });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CommandMcpServerOptions { RefusalCooldown = TimeSpan.FromDays(2) });
	}

	[TestMethod]
	public async Task Gate_ARefusedCommand_IsNotAskedAgainUntilTheCooldownHasPassed()
	{
		var callback = new RecordingApprovalCallback { Decide = _ => false };
		var time = new FakeTimeProvider();

		CommandMcpApprovalGate gate = CreateGate(callback, time);

		Assert.AreEqual(CommandMcpApprovalOutcome.Denied, await AskAsync(gate));
		Assert.AreEqual(CommandMcpApprovalOutcome.CoolingDown, await AskAsync(gate));

		time.Advance(TimeSpan.FromSeconds(29));

		Assert.AreEqual(CommandMcpApprovalOutcome.CoolingDown, await AskAsync(gate));
		Assert.AreEqual(TimeSpan.FromSeconds(1), gate.GetCooldownRemaining("rooms.list", "test"));
		Assert.HasCount(1, callback.Asks);

		time.Advance(TimeSpan.FromSeconds(2));

		callback.Decide = _ => true;

		Assert.AreEqual(CommandMcpApprovalOutcome.Allowed, await AskAsync(gate));
		Assert.HasCount(2, callback.Asks);
		Assert.AreEqual(TimeSpan.Zero, gate.GetCooldownRemaining("rooms.list", "test"));
	}

	[TestMethod]
	public async Task Gate_ARefusalOfOneCommand_LeavesAnotherCommandToBeAsked()
	{
		var callback = new RecordingApprovalCallback { Decide = ask => ask.CommandId != "rooms.list" };
		CommandMcpApprovalGate gate = CreateGate(callback, new FakeTimeProvider());

		Assert.AreEqual(CommandMcpApprovalOutcome.Denied, await AskAsync(gate, "rooms.list"));
		Assert.AreEqual(CommandMcpApprovalOutcome.Allowed, await AskAsync(gate, "rooms.rotate"));
		Assert.AreSequenceEqual(["rooms.list", "rooms.rotate"], [.. callback.Asks.Select(ask => ask.CommandId)]);
	}

	[TestMethod]
	public async Task Gate_AFault_StartsNoCooldown()
	{
		var callback = new RecordingApprovalCallback { Decide = _ => throw new InvalidOperationException("detail") };
		CommandMcpApprovalGate gate = CreateGate(callback, new FakeTimeProvider());

		Assert.AreEqual(CommandMcpApprovalOutcome.Failed, await AskAsync(gate));

		callback.Decide = _ => true;

		Assert.AreEqual(CommandMcpApprovalOutcome.Allowed, await AskAsync(gate));
		Assert.HasCount(2, callback.Asks);
	}

	[TestMethod]
	public async Task Gate_AZeroCooldown_AsksAgainAtOnce()
	{
		var callback = new RecordingApprovalCallback { Decide = _ => false };
		CommandMcpApprovalGate gate = CreateGate(callback, new FakeTimeProvider(), cooldown: TimeSpan.Zero);

		Assert.AreEqual(CommandMcpApprovalOutcome.Denied, await AskAsync(gate));
		Assert.AreEqual(CommandMcpApprovalOutcome.Denied, await AskAsync(gate));
		Assert.HasCount(2, callback.Asks);
	}

	[TestMethod]
	public async Task RunCommand_RetriedAfterARefusal_IsRefusedWithoutADialogAndNamesTheCooldown()
	{
		var commands = new RecordingMcpCommands();
		var probe = new RecordingApprovalCallback { Decide = _ => false };

		await using var host = McpTestHost.Start(commands.All(), serverOptions: probe.Options(refusalCooldown: TimeSpan.FromSeconds(60)));
		McpClient client = await host.ConnectAsync();

		CallToolResult first = await client.CallAsync("run_command", """{"id":"rooms.list"}""");
		CallToolResult retry = await client.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.AreEqual(true, first.IsError);
		Assert.StartsWith("Refused: ", first.Text());
		Assert.Contains("only after 60 seconds", first.Text());

		Assert.AreEqual(true, retry.IsError);
		Assert.StartsWith("Refused: ", retry.Text());
		Assert.Contains("did not ask again", retry.Text());
		Assert.HasCount(1, probe.Asks);
	}

	[TestMethod]
	public async Task RunCommand_ARefusalOfAClient_HoldsAcrossItsSessionsAndNotForAnotherClient()
	{
		var probe = new RecordingApprovalCallback { Decide = _ => false };

		await using var host = McpTestHost.Start(
			new RecordingMcpCommands().All(),
			serverOptions: probe.Options(refusalCooldown: TimeSpan.FromSeconds(60))
		);

		McpClient first = await host.ConnectAsync("coder");
		CallToolResult refused = await first.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.AreEqual(true, refused.IsError);

		// The agent reconnects, as it does after a restart, and its new session is held back as the old one was.
		await host.DisconnectAsync(first);

		McpClient again = await host.ConnectAsync("coder");
		CallToolResult held = await again.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.HasCount(1, probe.Asks, "A refusal outlives the session that heard it, so the same client is not asked at once.");
		Assert.Contains("did not allow the command", held.Text());

		// A second session of the same client at the same time shares the hold.
		McpClient parallel = await host.ConnectAsync("coder");
		await parallel.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.HasCount(1, probe.Asks);

		// Another client, and another command for the same client, are asked.
		McpClient other = await host.ConnectAsync("reviewer");
		await other.CallAsync("run_command", """{"id":"rooms.list"}""");
		await again.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1,"rooms":[3]}}""");

		Assert.HasCount(3, probe.Asks);
	}

	[TestMethod]
	public void RefusalHold_KeysOnTheClientAndTheCommand_AndEndsAfterTheDuration()
	{
		var time = new FakeTimeProvider();
		var hold = new CommandMcpRefusalTracker(TimeSpan.FromSeconds(30), time);

		hold.Record("coder", "rooms.list");

		Assert.AreEqual(TimeSpan.FromSeconds(30), hold.GetRemaining("coder", "rooms.list"));
		Assert.AreEqual(TimeSpan.Zero, hold.GetRemaining("reviewer", "rooms.list"));
		Assert.AreEqual(TimeSpan.Zero, hold.GetRemaining("coder", "rooms.rotate"));
		Assert.AreEqual(TimeSpan.Zero, hold.GetRemaining(string.Empty, "rooms.list"));

		time.Advance(TimeSpan.FromSeconds(31));

		Assert.AreEqual(TimeSpan.Zero, hold.GetRemaining("coder", "rooms.list"));
	}

	[TestMethod]
	public void RefusalHold_NeverMixesTheTwoNames_WhateverCharactersTheyHold()
	{
		var hold = new CommandMcpRefusalTracker(TimeSpan.FromSeconds(30), new FakeTimeProvider());

		hold.Record("a\u0001b", "c");

		Assert.AreEqual(TimeSpan.Zero, hold.GetRemaining("a", "b\u0001c"));
		Assert.AreEqual(TimeSpan.FromSeconds(30), hold.GetRemaining("a\u0001b", "c"));
	}

	[TestMethod]
	public void RefusalHold_DropsTheHoldsThatAreOverWhenItRecordsAnother_ForTheLifeOfTheServer()
	{
		var time = new FakeTimeProvider();
		var hold = new CommandMcpRefusalTracker(TimeSpan.FromSeconds(30), time);

		hold.Record("coder", "rooms.list");
		hold.Record("reviewer", "rooms.list");
		time.Advance(TimeSpan.FromSeconds(20));
		hold.Record("coder", "rooms.rotate");

		Assert.AreEqual(3, hold.Count, "No hold is over yet.");

		time.Advance(TimeSpan.FromSeconds(15));
		hold.Record("tester", "rooms.list");

		Assert.AreEqual(2, hold.Count, "The two holds that ended leave, and the one of the other command and the new one stay.");
		Assert.AreEqual(TimeSpan.FromSeconds(15), hold.GetRemaining("coder", "rooms.rotate"));
	}

	[TestMethod]
	public async Task ServerInstructions_NameTheCooldownWhenThereIsOne_AndTheOldAdviceWhenThereIsNone()
	{
		var probe = new RecordingApprovalCallback();

		await using var withCooldown = McpTestHost.Start(
			new RecordingMcpCommands().All(),
			serverOptions: probe.Options(refusalCooldown: TimeSpan.FromSeconds(45))
		);

		await using var without = McpTestHost.Start(new RecordingMcpCommands().All(), serverOptions: probe.Options(refusalCooldown: TimeSpan.Zero));

		McpClient first = await withCooldown.ConnectAsync();
		McpClient second = await without.ConnectAsync();

		Assert.Contains("for 45 seconds", first.ServerInstructions!);
		Assert.Contains("do not call it again at once", first.ServerInstructions!);
		Assert.DoesNotContain("call it again to ask again", first.ServerInstructions!);
		Assert.Contains("call it again to ask again", second.ServerInstructions!);
	}
}
