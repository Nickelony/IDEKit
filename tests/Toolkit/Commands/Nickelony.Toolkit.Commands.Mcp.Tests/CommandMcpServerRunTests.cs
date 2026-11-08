using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

[TestClass]
public sealed class CommandMcpServerRunTests
{
	private sealed record QuotedAnswer(string Text);

	[TestMethod]
	public async Task RunCommand_WithAnAnswerThatHoldsMarkup_ReturnsItUnescaped()
	{
		var command = CommandDescriptor.Create<QuotedAnswer>(
			"text.read",
			CommandKind.Query,
			(_, _) => Task.FromResult(new QuotedAnswer("a<b>+'c'&d"))
		);

		await using var host = McpTestHost.Start([command]);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"text.read"}""");

		Assert.AreEqual("""{"text":"a<b>+'c'&d"}""", result.Text());
	}

	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	[TestMethod]
	public async Task RunCommand_ACompletedAction_ReturnsItsAnswerAsJson()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1,"rooms":[12,13]}}""");

		Assert.AreNotEqual(true, result.IsError);
		Assert.HasCount(1, result.Content);
		Assert.AreEqual("""{"rooms":[12,13]}""", result.Text());
	}

	[TestMethod]
	public async Task RunCommand_AQuery_IsCallableWithoutArguments()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult omitted = await client.CallAsync("run_command", """{"id":"rooms.list"}""");
		CallToolResult empty = await client.CallAsync("run_command", """{"id":"rooms.list","arguments":{}}""");
		CallToolResult nullArguments = await client.CallAsync("run_command", """{"id":"rooms.list","arguments":null}""");

		foreach (CallToolResult result in new[] { omitted, empty, nullArguments })
		{
			Assert.AreNotEqual(true, result.IsError);
			Assert.AreEqual("""{"rooms":[1,2,3]}""", result.Text());
		}
	}

	[TestMethod]
	public async Task RunCommand_ACommandThatAnswersNothing_SaysCompleted()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"test.nothing"}""");

		Assert.AreNotEqual(true, result.IsError);
		Assert.AreEqual("Completed.", result.Text());
	}

	[TestMethod]
	public async Task RunCommand_NoCommandWithTheId_IsNotFound()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"rooms.spin"}""");

		Assert.AreEqual(true, result.IsError);
		Assert.AreEqual("NotFound: No command has the id 'rooms.spin'. Use list_commands to find an id.", result.Text());
	}

	[TestMethod]
	[DataRow("rooms rotate")]
	[DataRow("rooms.rotate ")]
	[DataRow(" ")]
	[DataRow("rooms.rotate\n{}")]
	public async Task RunCommand_AnIdWithWhitespace_IsInvalidArgumentsAndNotAnException(string id)
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", $$"""{"id":{{System.Text.Json.JsonSerializer.Serialize(id)}}}""");

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("InvalidArguments: 'id' holds whitespace or a control character", result.Text());
		Assert.AreEqual(0, commands.RotateRuns);
		Assert.IsEmpty(host.Ran, "A name that no command can have starts no run.");
	}

	[TestMethod]
	public async Task RunCommand_ACatalogThatAnswersForAnyId_RunsTheCommandItReturnsUnderItsOwnId()
	{
		var commands = new RecordingMcpCommands();
		CommandDescriptor list = commands.All().Single(descriptor => descriptor.Id == "rooms.list");

		await using var host = McpTestHost.Start(commands.All(), catalog: new AnyIdCatalog(list));
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"list"}""");

		Assert.AreNotEqual(true, result.IsError);
		Assert.AreEqual("""{"rooms":[1,2,3]}""", result.Text());

		Assert.AreEqual(
			"rooms.list",
			host.Ran.Single().Request.CommandId,
			"The request is built from the descriptor, so the id the agent typed never reaches the request."
		);
	}

	[TestMethod]
	[DataRow("""{}""", "InvalidArguments: 'id' is required. Use list_commands to find an id.")]
	[DataRow("""{"id":null}""", "InvalidArguments: 'id' is required. Use list_commands to find an id.")]
	[DataRow("""{"id":["rooms.list"]}""", "InvalidArguments: 'id' must be a string.")]
	public async Task RunCommand_ABadId_IsAnInvalidArgumentsErrorOfTheTool(string arguments, string expected)
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", arguments);

		Assert.AreEqual(true, result.IsError);
		Assert.AreEqual(expected, result.Text());
	}

	[TestMethod]
	[DataRow(
		"""{"id":"rooms.rotate","argument":{"quarterTurns":1}}""",
		"InvalidArguments: The tool 'run_command' has no argument 'argument'. It takes: id, arguments."
	)]
	[DataRow(
		"""{"id":"rooms.rotate","args":{},"Id":"x"}""",
		"InvalidArguments: The tool 'run_command' has no arguments 'args', 'Id'. It takes: id, arguments."
	)]
	public async Task RunCommand_AKeyOutsideTheSchema_IsAnInvalidArgumentsErrorThatNamesTheAllowedKeysAndRunsNothing(string arguments, string expected)
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", arguments);

		Assert.AreEqual(true, result.IsError);
		Assert.AreEqual(expected, result.Text());
		Assert.AreEqual(0, commands.RotateRuns);
		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	public async Task RunCommand_AnIdLongerThanTheLimit_IsAnInvalidArgumentsErrorAndStartsNoRun()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", $$"""{"id":"{{new string('a', 257)}}"}""");

		Assert.AreEqual(true, result.IsError);

		Assert.AreEqual(
			"InvalidArguments: 'id' is longer than 256 characters, which no command id is. Use list_commands to find an id.",
			result.Text()
		);

		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	[DataRow("""{"id":"rooms.rotate","arguments":{"quarterTurns":"x"}}""", "quarterTurns")]
	[DataRow("""{"id":"rooms.rotate","arguments":{"quarterTurns":1,"room":[2]}}""", "room")]
	[DataRow("""{"id":"rooms.rotate","arguments":{}}""", "quarterTurns")]
	[DataRow("""{"id":"rooms.rotate","arguments":[1]}""", "")]
	[DataRow("""{"id":"rooms.rotate","arguments":"{}"}""", "")]
	public async Task RunCommand_ArgumentsThatDoNotBind_AreInvalidArgumentsThatPointToTheSchema(string arguments, string field)
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", arguments);

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("InvalidArguments: ", result.Text());
		Assert.Contains(field, result.Text());
		Assert.EndsWith(" Use describe_command to read the schema of the arguments.", result.Text());
		Assert.AreEqual(0, commands.RotateRuns);
	}

	[TestMethod]
	public async Task RunCommand_AnUnknownArgument_NamesWhatTheCommandTakesAndLeavesTheMessageOfTheRunAlone()
	{
		await using var host = McpTestHost.Start([CreateItemsCommand()]);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"items.list","arguments":{"filter":"a","name":"b"}}""");

		Assert.AreEqual(true, result.IsError);

		Assert.AreEqual(
			"InvalidArguments: The command 'items.list' has no argument 'name'. It takes: filter, limit, recursive. Use describe_command to read the schema of the arguments.",
			result.Text()
		);

		Assert.DoesNotContain("ListItemsArguments", result.Text());

		CommandRunResult run = host.Ran.Single().Result;

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, run.Outcome);
		Assert.StartsWith("Invalid argument 'name': ", run.Message);
		Assert.Contains("ListItemsArguments", run.Message);
	}

	[TestMethod]
	public async Task RunCommand_SeveralUnknownArguments_AreAllNamedAndAKnownNameInAnotherCaseIsNot()
	{
		await using var host = McpTestHost.Start([CreateItemsCommand()]);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"items.list","arguments":{"Filter":"a","foo":1,"bar":2}}""");

		Assert.StartsWith(
			"InvalidArguments: The command 'items.list' has no arguments 'foo', 'bar'. It takes: filter, limit, recursive. ",
			result.Text()
		);
	}

	[TestMethod]
	public async Task RunCommand_AnArgumentToACommandThatTakesNone_SaysItTakesNone()
	{
		var command = CommandDescriptor.Create<QuotedAnswer>("text.read", CommandKind.Query, (_, _) => Task.FromResult(new QuotedAnswer("a")));

		await using var host = McpTestHost.Start([command]);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"text.read","arguments":{"x":1}}""");

		Assert.StartsWith("InvalidArguments: The command 'text.read' has no argument 'x'. It takes no arguments. ", result.Text());
	}

	[TestMethod]
	public async Task RunCommand_AWrongValueOfAKnownArgument_KeepsTheWordingOfTheSerializer()
	{
		await using var host = McpTestHost.Start([CreateItemsCommand()]);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"items.list","arguments":{"limit":"many"}}""");

		Assert.StartsWith("InvalidArguments: Invalid argument 'limit': ", result.Text());
		Assert.DoesNotContain("has no argument", result.Text());
	}

	private sealed record ListItemsArguments(string? Filter = null, int Limit = 10, bool Recursive = false);

	private static CommandDescriptor CreateItemsCommand()
	{
		return CommandDescriptor.Create<ListItemsArguments, QuotedAnswer>(
			"items.list",
			CommandKind.Query,
			(_, _, _) => Task.FromResult(new QuotedAnswer("a"))
		);
	}

	[TestMethod]
	public async Task RunCommand_ACommandThatIsUnavailable_CarriesTheReasonToChange()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"test.unavailable"}""");

		Assert.AreEqual(true, result.IsError);
		Assert.AreEqual("Unavailable: No rooms are selected. Pass 'rooms' or select a room.", result.Text());
	}

	[TestMethod]
	public async Task RunCommand_AHandlerThatThrows_IsFailedAndTheServerKeepsAnswering()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult failed = await client.CallAsync("run_command", """{"id":"test.throw"}""");
		CallToolResult next = await client.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.AreEqual(true, failed.IsError);
		Assert.StartsWith("Failed: The room table is corrupt.", failed.Text());
		Assert.Contains("so a change to the call will not fix it", failed.Text());
		Assert.AreNotEqual(true, next.IsError);
		Assert.AreEqual(CommandRunOutcome.Failed, host.Ran.Single(entry => entry.Request.CommandId == "test.throw").Result.Outcome);
	}

	[TestMethod]
	public async Task RunCommand_ACancelNotificationFromTheClient_ReachesTheHandlerAsItsTokenAndEndsTheRunAsCanceled()
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All());
		await using FakeRawMcpClient session = await FakeRawMcpClient.ConnectAsync(host);

		await session.SendAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"run_command","arguments":{"id":"test.wait"}}}""");
		await commands.WaitStarted.Task.WaitAsync(s_timeout);

		await session.SendAsync(
			$$$"""{"jsonrpc":"2.0","method":"{{{FakeRawMcpClient.CancelMethod}}}","params":{"requestId":2,"reason":"The person interrupted the call."}}"""
		);

		await commands.WaitCanceled.Task.WaitAsync(s_timeout);

		await TestPolling.UntilAsync(() => host.Ran.Any(entry => entry.Result.Outcome == CommandRunOutcome.Canceled), s_timeout);

		await session.SendAsync("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"run_command","arguments":{"id":"rooms.list"}}}""");

		Assert.Contains("\"id\":3", await session.ReadLineAsync(), "The session survives the cancellation of one call.");
	}

	[TestMethod]
	public async Task RunCommand_AnInteractiveCommand_IsRefusedWithTheReasonAndNeverStarts()
	{
		var commands = new RecordingMcpCommands();
		using var logger = new RecordingLogger();

		await using var host = McpTestHost.Start(commands.All(), logger: logger);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"window.settings"}""");

		Assert.AreEqual(true, result.IsError);

		Assert.AreEqual(
			"Refused: The command 'window.settings' is interactive, which means it needs a person at the application, so an agent cannot run it.",
			result.Text()
		);

		Assert.AreEqual(0, commands.InteractiveRuns);
		Assert.IsEmpty(host.Ran, "A refusal is no run, and the runner never saw the request.");

		Assert.IsTrue(
			logger.Entries.Any(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("window.settings", StringComparison.Ordinal))
		);
	}

	[TestMethod]
	public async Task RunCommand_APreset_IsRefusedBecauseTheAgentCanPassTheArgumentsItself()
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All());
		McpClient client = await host.ConnectAsync();

		CallToolResult preset = await client.CallAsync("run_command", """{"id":"rooms.rotateClockwise"}""");
		CallToolResult target = await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":-1}}""");

		Assert.AreEqual(true, preset.IsError);
		Assert.StartsWith("Refused: The command 'rooms.rotateClockwise' is a preset", preset.Text());
		Assert.Contains("Run 'rooms.rotate' and pass the arguments yourself.", preset.Text());
		Assert.AreNotEqual(true, target.IsError);
		Assert.AreEqual(1, commands.RotateRuns, "Only the call that named the target ran it.");
	}

	[TestMethod]
	public async Task RunCommand_APresetWhoseTargetTheAgentCannotRun_IsRefusedWithoutNamingTheTarget()
	{
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All(), isExposed: descriptor => descriptor.Id != "rooms.rotate");
		McpClient client = await host.ConnectAsync();

		CallToolResult preset = await client.CallAsync("run_command", """{"id":"rooms.rotateClockwise"}""");

		Assert.AreEqual(true, preset.IsError);
		Assert.StartsWith("Refused: The command 'rooms.rotateClockwise' is a preset", preset.Text());
		Assert.DoesNotContain("rooms.rotate'", preset.Text(), "A refusal does not reveal an id the rule hides.");
		Assert.Contains("not available to an agent", preset.Text());
	}

	[TestMethod]
	public async Task RunCommand_AHandlerThatRejectsAnArgument_AnswersInvalidArgumentsWithItsReason()
	{
		var rotate = CommandDescriptor.Create<RecordingMcpCommands.RotateArguments, int>(
			"rooms.rotate",
			CommandKind.Action,

			(arguments, _, _) =>
				throw new CommandInvalidArgumentsException($"Room {arguments.QuarterTurns} does not exist. Pass a room from 0 to 12.")
		);

		await using var host = McpTestHost.Start([rotate]);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":99}}""");

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("InvalidArguments: Room 99 does not exist. Pass a room from 0 to 12.", result.Text());
	}

	[TestMethod]
	public async Task RunCommand_ACommandTheRuleDoesNotExpose_IsNotFoundThoughTheRunnerHoldsIt()
	{
		var commands = new RecordingMcpCommands();
		CommandDescriptor[] all = [.. commands.All()];

		await using var host = McpTestHost.Start(all, isExposed: descriptor => descriptor.Id == "rooms.list");
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1}}""");

		Assert.AreEqual(true, result.IsError);
		Assert.AreEqual("NotFound: No command has the id 'rooms.rotate'. Use list_commands to find an id.", result.Text());
		Assert.AreEqual(0, commands.RotateRuns, "The rule picks the whole set an agent can reach.");
		Assert.StartsWith("Showing 1-1 of 1 commands.", (await client.CallAsync("list_commands")).Text());
		Assert.IsTrue(host.Runner.CanRun("rooms.list"), "The runner itself still runs what the rule hides from an agent.");
	}

	[TestMethod]
	public async Task RunCommand_AnImageAttachment_BecomesImageContent()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"view.capture"}""");

		Assert.AreNotEqual(true, result.IsError);
		Assert.HasCount(2, result.Content);
		Assert.AreEqual("""{"width":640,"height":480}""", result.Text());

		var image = (ImageContentBlock)result.Content[1];

		Assert.AreEqual("image/png", image.MimeType);
		Assert.AreSequenceEqual(RecordingMcpCommands.Png, image.DecodedData.ToArray());
		Assert.AreEqual("viewport.png", image.Meta?["name"]?.GetValue<string>());
	}

	[TestMethod]
	public async Task RunCommand_AnAttachmentThatIsNoImage_BecomesAnEmbeddedBlob()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"view.export"}""");

		var embedded = (EmbeddedResourceBlock)result.Content[1];
		var blob = (BlobResourceContents)embedded.Resource;

		Assert.AreEqual("text/plain", blob.MimeType);
		Assert.AreEqual("attachment:///scene.txt", blob.Uri);
		Assert.AreSequenceEqual("scene"u8.ToArray(), blob.DecodedData.ToArray());
	}

	[TestMethod]
	public async Task RunCommand_EveryRunOfAnAgent_IsReportedByRanWithTheRequestAndTheResult()
	{
		await using var host = McpTestHost.Start(new RecordingMcpCommands().All());
		McpClient client = await host.ConnectAsync();

		await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":2,"rooms":[5]}}""");
		await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":"x"}}""");
		await client.CallAsync("run_command", """{"id":"test.unavailable"}""");

		Assert.HasCount(3, host.Ran);
		Assert.AreEqual("""rooms.rotate {"quarterTurns":2,"rooms":[5]}""", host.Ran[0].Request.ToString());
		Assert.AreEqual(CommandRunOutcome.Completed, host.Ran[0].Result.Outcome);
		Assert.AreEqual(CommandRunOutcome.InvalidArguments, host.Ran[1].Result.Outcome);
		Assert.AreEqual(CommandRunOutcome.Unavailable, host.Ran[2].Result.Outcome);
	}

	[TestMethod]
	public async Task RunCommand_WithADispatcher_StartsTheHandlerOnTheDispatcherThreadAndNeverBlocksThePipe()
	{
		using var dispatcher = new FakeThreadDispatcher();
		var commands = new RecordingMcpCommands();

		await using var host = McpTestHost.Start(commands.All(), new CommandRunnerOptions { Dispatcher = dispatcher });
		McpClient client = await host.ConnectAsync();

		await client.CallAsync("run_command", """{"id":"rooms.rotate","arguments":{"quarterTurns":1}}""");
		Assert.AreEqual(dispatcher.ThreadId, commands.RotateThread);

		Task<CallToolResult> blocked = client.CallAsync("run_command", """{"id":"test.block"}""");
		int blockedThread = await commands.BlockStarted.Task.WaitAsync(s_timeout);

		// The dispatcher thread is busy, as a UI thread is while a command works. The pipe and the tools that need no UI thread still answer.
		Assert.AreEqual(dispatcher.ThreadId, blockedThread);

		CallToolResult listing = await client.CallAsync("list_commands").WaitAsync(s_timeout);

		Assert.AreNotEqual(true, listing.IsError);
		Assert.IsFalse(blocked.IsCompleted);

		commands.BlockRelease.Set();
		CallToolResult done = await blocked.WaitAsync(s_timeout);

		Assert.AreEqual("""{"rooms":[9]}""", done.Text());
	}

	[TestMethod]
	public async Task RunCommand_ADispatcherThatRefusesWork_IsUnavailable()
	{
		using var dispatcher = new FakeThreadDispatcher { RefusesWork = true };

		await using var host = McpTestHost.Start(new RecordingMcpCommands().All(), new CommandRunnerOptions { Dispatcher = dispatcher });
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_command", """{"id":"rooms.list"}""");

		Assert.AreEqual(true, result.IsError);
		Assert.StartsWith("Unavailable: The dispatcher refused the work", result.Text());
	}

	// A catalog of a host may answer for every id, so the bridge cannot rely on the lookup to run the command under the id the agent typed.
	private sealed class AnyIdCatalog(CommandDescriptor descriptor) : ICommandCatalog
	{
		public IReadOnlyList<CommandDescriptor> Descriptors { get; } = [descriptor];

		public bool TryGetDescriptor(string id, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out CommandDescriptor? found)
		{
			found = descriptor;
			return true;
		}
	}
}
