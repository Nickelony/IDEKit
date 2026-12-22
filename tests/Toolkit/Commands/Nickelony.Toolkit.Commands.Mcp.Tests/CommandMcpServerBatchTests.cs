using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Nickelony.Toolkit.Commands.Mcp.Tests;

[TestClass]
public sealed class CommandMcpServerBatchTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	// A wait with no event to observe: the batch must not start while the action before it holds the turn.
	private static readonly TimeSpan s_quiet = TimeSpan.FromMilliseconds(400);

	private static McpTestHost Start(RecordingMcpBatchDocument document, CommandMcpServerOptions? serverOptions = null, Func<CommandDescriptor, bool>? isExposed = null) =>
		McpTestHost.Start(document.Commands(), options: document.Options(), isExposed: isExposed, serverOptions: serverOptions);

	[TestMethod]
	public async Task ListTools_ARunnerThatRunsBatches_ListsRunBatchAndTheServerInstructionsNameIt()
	{
		await using McpTestHost host = Start(new RecordingMcpBatchDocument());
		McpClient client = await host.ConnectAsync();

		IList<McpClientTool> tools = await client.ListToolsAsync();

		Assert.AreSequenceEqual(["list_commands", "describe_command", "run_command", "query_command", "run_batch"], tools.Select(tool => tool.Name));
		Assert.IsNotNull(client.ServerInstructions);
		Assert.Contains("run_batch runs several commands as one change", client.ServerInstructions);
	}

	[TestMethod]
	public async Task ListTools_ARunnerWithoutBatches_OmitsRunBatch_AndACallOfItIsNoTool()
	{
		await using var host = McpTestHost.Start(new RecordingMcpBatchDocument().Commands());
		McpClient client = await host.ConnectAsync();

		IList<McpClientTool> tools = await client.ListToolsAsync();

		Assert.DoesNotContain("run_batch", tools.Select(tool => tool.Name).ToList());
		Assert.DoesNotContain("run_batch", client.ServerInstructions ?? string.Empty);

		CallToolResult result = await CallOrErrorAsync(client, """{"commands":[{"id":"doc.count"}]}""");

		Assert.IsTrue(result.IsError);
		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	public void ExtraTools_TheNameRunBatch_IsReservedForTheBridge()
	{
		var tool = new CommandMcpToolDescriptor(
			"run_batch",
			description: "A tool of the host.",
			inputSchema: JsonDocument.Parse("""{"type":"object"}""").RootElement,
			(_, _) => Task.FromResult(new CommandMcpToolResult(""))
		);

		Assert.ThrowsExactly<ArgumentException>(() => new CommandMcpServerOptions { ExtraTools = [tool] });
	}

	[TestMethod]
	public async Task RunBatch_ACompletedBatch_KeepsOneStepAndAnswersEachRunInOrder()
	{
		var document = new RecordingMcpBatchDocument();
		await using McpTestHost host = Start(document);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync(
			"run_batch",
			"""{"title":"Add two","commands":[{"id":"doc.add","arguments":{"value":"a"}},{"id":"doc.count"},{"id":"doc.add","arguments":{"value":"b"}}]}"""
		);

		Assert.AreNotEqual(true, result.IsError, result.Text());
		Assert.AreEqual(
			"""{"kept":true,"preview":false,"runs":[{"id":"doc.add","answer":{"values":1}},{"id":"doc.count","answer":{"values":1}},{"id":"doc.add","answer":{"values":2}}]}""",
			result.Text()
		);

		Assert.AreSequenceEqual(["a", "b"], document.Values);
		Assert.AreSequenceEqual(["Add two"], document.KeptSteps);
		Assert.HasCount(3, host.Ran);
		Assert.IsTrue(host.Ran.All(run => run.Batch is { Title: "Add two", Preview: false }));
	}

	[TestMethod]
	public async Task RunBatch_WithoutATitle_NamesTheStepByItsCommands_AndABlankTitleIsNone()
	{
		var document = new RecordingMcpBatchDocument();
		await using McpTestHost host = Start(document);
		McpClient client = await host.ConnectAsync();

		_ = await client.CallAsync("run_batch", """{"commands":[{"id":"doc.add","arguments":{"value":"a"}},{"id":"doc.add","arguments":{"value":"b"}}]}""");
		_ = await client.CallAsync("run_batch", """{"title":"  ","commands":[{"id":"doc.add","arguments":{"value":"c"}}]}""");
		_ = await client.CallAsync("run_batch", "{\"title\":\"Two\\nlines\",\"commands\":[{\"id\":\"doc.add\",\"arguments\":{\"value\":\"d\"}}]}");

		Assert.AreSequenceEqual(["Add value", "Add value", "Two lines"], document.KeptSteps);
	}

	[TestMethod]
	public async Task RunBatch_APreview_AnswersAndKeepsNothing()
	{
		var document = new RecordingMcpBatchDocument();
		await using McpTestHost host = Start(document);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync(
			"run_batch",
			"""{"preview":true,"commands":[{"id":"doc.add","arguments":{"value":"a"}},{"id":"doc.count"}]}"""
		);

		Assert.AreNotEqual(true, result.IsError, result.Text());
		Assert.AreEqual(
			"""{"kept":false,"preview":true,"runs":[{"id":"doc.add","answer":{"values":1}},{"id":"doc.count","answer":{"values":1}}]}""",
			result.Text()
		);

		Assert.IsEmpty(document.Values);
		Assert.IsEmpty(document.KeptSteps);
	}

	[TestMethod]
	public async Task RunBatch_ACommandThatDoesNotComplete_TakesBackTheOnesBeforeItAndNamesIt()
	{
		var document = new RecordingMcpBatchDocument();
		await using McpTestHost host = Start(document);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync(
			"run_batch",
			"""{"commands":[{"id":"doc.add","arguments":{"value":"a"}},{"id":"doc.locked"},{"id":"doc.add","arguments":{"value":"b"}}]}"""
		);

		Assert.IsTrue(result.IsError);
		Assert.AreEqual(
			"Unavailable: Command 2 of 3, 'doc.locked', ended as Unavailable: The document is locked. The batch took back the commands before it, so nothing changed.",
			result.Text()
		);

		Assert.IsEmpty(document.Values);
		Assert.IsEmpty(document.KeptSteps);
		Assert.HasCount(2, host.Ran, "The command after the failure never ran.");
	}

	[TestMethod]
	public async Task RunBatch_ARevertThatTheStepRefuses_SaysNothingWasTakenBackAndNotToRunItAgain()
	{
		var document = new RecordingMcpBatchDocument { RevertRefusal = "Another change reached the document." };
		await using McpTestHost host = Start(document);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync(
			"run_batch",
			"""{"title":"Add a","commands":[{"id":"doc.add","arguments":{"value":"a"}},{"id":"doc.locked"}]}"""
		);

		Assert.IsTrue(result.IsError);
		Assert.AreEqual(
			"Failed: Command 2 of 2, 'doc.locked', ended as Unavailable: The document is locked. "
				+ "The batch took none of its changes back, so the document still holds them, and the undo step keeps what it holds as it keeps "
				+ "a kept batch: Another change reached the document. "
				+ "Nothing was taken back, so the document still holds the changes. Do not run the batch again: read the state with a query instead.",
			result.Text()
		);

		Assert.AreSequenceEqual(["a"], document.Values);
		Assert.AreSequenceEqual(["Add a"], document.KeptSteps);
	}

	[TestMethod]
	public async Task RunBatch_ARevertThatTakesBackOnlyPart_SaysSoAndNotToRunItAgain()
	{
		var document = new RecordingMcpBatchDocument { DroppedOnRevert = 1 };
		await using McpTestHost host = Start(document);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync(
			"run_batch",
			"""{"title":"Add two","commands":[{"id":"doc.add","arguments":{"value":"a"}},{"id":"doc.add","arguments":{"value":"b"}},{"id":"doc.locked"}]}"""
		);

		Assert.IsTrue(result.IsError);
		Assert.AreEqual(
			"Failed: Command 3 of 3, 'doc.locked', ended as Unavailable: The document is locked. "
				+ "The batch could not take back all of its changes, so what it could not take back stays with no step to undo: "
				+ "Part of \"Add two\" could not be taken back, because a history was cleared. The rest was taken back. "
				+ "The batch was not fully taken back, so the document still holds some or all of its changes. "
				+ "Do not run the batch again: read the state with a query instead.",
			result.Text()
		);

		Assert.AreSequenceEqual(["a"], document.Values);
		Assert.IsEmpty(document.KeptSteps);
	}

	[TestMethod]
	public async Task RunBatch_APreviewWhoseRevertTakesBackNothing_SaysThatItWasNotFullyTakenBack()
	{
		var document = new RecordingMcpBatchDocument { DroppedOnRevert = 1 };
		await using McpTestHost host = Start(document);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync(
			"run_batch",
			"""{"title":"Add a","preview":true,"commands":[{"id":"doc.add","arguments":{"value":"a"}}]}"""
		);

		Assert.IsTrue(result.IsError, "A preview that left a change behind never answers that it kept nothing.");
		Assert.AreEqual(
			"Failed: The preview ran every command, but it could not take back all of the changes, "
				+ "so what it could not take back stays with no step to undo: "
				+ "\"Add a\" could not be taken back, because a history was cleared. "
				+ "The batch was not fully taken back, so the document still holds some or all of its changes. "
				+ "Do not run the batch again: read the state with a query instead.",
			result.Text()
		);

		Assert.AreSequenceEqual(["a"], document.Values);
	}

	[TestMethod]
	public async Task RunBatch_AStepThatCannotOpen_SaysTheApplicationRaisedItAsItOpenedTheStep()
	{
		var document = new RecordingMcpBatchDocument { FailureOnOpen = new InvalidOperationException("The history is locked.") };
		await using McpTestHost host = Start(document);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_batch", """{"commands":[{"id":"doc.add","arguments":{"value":"a"}}]}""");

		Assert.IsTrue(result.IsError);
		Assert.AreEqual(
			"Failed: The undo step of the batch could not open, so no command ran: The history is locked. "
				+ "The application raised this error as it opened the undo step of the batch, so a change to the call will not fix it.",
			result.Text()
		);

		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	public async Task RunBatch_AnUnknownOrHiddenId_IsNotFoundBeforeAnythingRuns()
	{
		var document = new RecordingMcpBatchDocument();
		await using McpTestHost host = Start(document, isExposed: descriptor => descriptor.Id != "doc.count");
		McpClient client = await host.ConnectAsync();

		CallToolResult unknown = await client.CallAsync("run_batch", """{"commands":[{"id":"doc.add","arguments":{"value":"a"}},{"id":"doc.nope"}]}""");
		CallToolResult hidden = await client.CallAsync("run_batch", """{"commands":[{"id":"doc.add","arguments":{"value":"a"}},{"id":"doc.count"}]}""");

		Assert.AreEqual(
			"NotFound: Command 2 of 2: no command has the id 'doc.nope'. Use list_commands to find an id. No command ran.",
			unknown.Text()
		);

		Assert.AreEqual(
			"NotFound: Command 2 of 2: no command has the id 'doc.count'. Use list_commands to find an id. No command ran.",
			hidden.Text()
		);

		Assert.IsEmpty(document.Values);
		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	[DataRow("doc.addA")]
	[DataRow("doc.ask")]
	public async Task RunBatch_APresetOrAnInteractiveCommand_IsRefusedBeforeAnythingRuns(string id)
	{
		var document = new RecordingMcpBatchDocument();
		await using McpTestHost host = Start(document);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_batch", $$$"""{"commands":[{"id":"doc.add","arguments":{"value":"a"}},{"id":"{{{id}}}"}]}""");

		Assert.IsTrue(result.IsError);
		Assert.StartsWith($"Refused: Command 2 of 2: the command '{id}' ", result.Text());
		Assert.EndsWith(" No command ran.", result.Text());
		Assert.IsEmpty(document.Values);
		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	public async Task RunBatch_ArgumentsThatDoNotBind_AreRefusedBeforeAnythingRuns()
	{
		var document = new RecordingMcpBatchDocument();
		await using McpTestHost host = Start(document);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_batch", """{"commands":[{"id":"doc.add","arguments":{"value":"a"}},{"id":"doc.add","arguments":{"value":3}}]}""");

		Assert.IsTrue(result.IsError);
		Assert.StartsWith("InvalidArguments: Command 2 of 2, 'doc.add', cannot run, so no command ran: ", result.Text());
		Assert.IsEmpty(document.Values);
		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	[DataRow("""{}""", "'commands' is required")]
	[DataRow("""{"commands":{}}""", "'commands' is required")]
	[DataRow("""{"commands":[]}""", "'commands' must hold from 1 to 100 commands, and this holds 0.")]
	[DataRow("""{"commands":[1]}""", "Command 1 of 1 must be an object")]
	[DataRow("""{"commands":[{"id":"doc.count","argument":{}}]}""", "Command 1 of 1: The tool 'run_batch' has no argument 'argument'.")]
	[DataRow("""{"commands":[{"arguments":{}}]}""", "Command 1 of 1: 'id' is required.")]
	[DataRow("""{"commands":[{"id":"doc.count"}],"preview":"yes"}""", "'preview' must be true or false.")]
	[DataRow("""{"commands":[{"id":"doc.count"}],"title":5}""", "'title' must be a string.")]
	[DataRow("""{"commands":[{"id":"doc.count"}],"dryRun":true}""", "The tool 'run_batch' has no argument 'dryRun'.")]
	public async Task RunBatch_AShapeOutsideTheSchema_IsInvalidArgumentsAndRunsNothing(string arguments, string expected)
	{
		var document = new RecordingMcpBatchDocument();
		await using McpTestHost host = Start(document);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_batch", arguments);

		Assert.IsTrue(result.IsError);
		Assert.StartsWith("InvalidArguments: ", result.Text());
		Assert.Contains(expected, result.Text());
		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	public async Task RunBatch_MoreCommandsThanTheBound_IsInvalidArguments()
	{
		await using McpTestHost host = Start(new RecordingMcpBatchDocument());
		McpClient client = await host.ConnectAsync();

		string commands = string.Join(",", Enumerable.Repeat("""{"id":"doc.count"}""", 101));
		CallToolResult result = await client.CallAsync("run_batch", $$"""{"commands":[{{commands}}]}""");

		Assert.AreEqual("InvalidArguments: 'commands' must hold from 1 to 100 commands, and this holds 101.", result.Text());
		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	public async Task RunBatch_APreviewWhoseAnswerPassesTheTextBound_IsTooLarge()
	{
		var document = new RecordingMcpBatchDocument();
		await using McpTestHost host = Start(document, new CommandMcpServerOptions { MaxTextBytes = 40 });
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync(
			"run_batch",
			"""{"preview":true,"commands":[{"id":"doc.add","arguments":{"value":"a"}},{"id":"doc.count"}]}"""
		);

		Assert.IsTrue(result.IsError);
		Assert.StartsWith("TooLarge: ", result.Text());
		Assert.IsEmpty(document.Values, "The preview kept nothing, so asking again for less is safe.");
	}

	[TestMethod]
	public async Task RunBatch_AKeptBatchWhoseAnswersPassTheTextBound_SaysWhatRanWithoutTheAnswers()
	{
		var document = new RecordingMcpBatchDocument();
		await using McpTestHost host = Start(document, new CommandMcpServerOptions { MaxTextBytes = 3000 });
		McpClient client = await host.ConnectAsync();

		string commands = string.Join(",", Enumerable.Range(0, 100).Select(index => $$$"""{"id":"doc.add","arguments":{"value":"v{{{index}}}"}}"""));
		CallToolResult result = await client.CallAsync("run_batch", $$"""{"commands":[{{commands}}]}""");

		Assert.AreNotEqual(true, result.IsError, result.Text());

		using JsonDocument answer = JsonDocument.Parse(result.Text());

		Assert.IsTrue(answer.RootElement.GetProperty("kept").GetBoolean());
		Assert.AreEqual(100, answer.RootElement.GetProperty("runs").GetArrayLength());
		Assert.IsFalse(answer.RootElement.GetProperty("runs")[0].TryGetProperty("answer", out _));
		Assert.Contains("The changes were kept, so do not run the batch again", answer.RootElement.GetProperty("note").GetString() ?? string.Empty);
		Assert.HasCount(100, document.Values);
	}

	[TestMethod]
	public async Task RunBatch_AKeptBatchWhoseCommandListPassesTheTextBound_SaysItsChangesWereKept()
	{
		var document = new RecordingMcpBatchDocument();
		await using McpTestHost host = Start(document, new CommandMcpServerOptions { MaxTextBytes = 40 });
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_batch", """{"commands":[{"id":"doc.add","arguments":{"value":"a"}},{"id":"doc.count"}]}""");

		Assert.IsTrue(result.IsError);
		Assert.AreEqual(
			"TooLarge: The batch ran and its changes were kept, but even the list of its commands passes the bound of the text the bridge sends. Do not run it again: read the state with a query instead.",
			result.Text()
		);

		Assert.AreSequenceEqual(["a"], document.Values);
	}

	[TestMethod]
	public async Task RunBatch_AnArgumentTheCommandLacks_IsNamedWithTheArgumentsItTakes()
	{
		var document = new RecordingMcpBatchDocument();
		await using McpTestHost host = Start(document);
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync(
			"run_batch",
			"""{"commands":[{"id":"doc.count"},{"id":"doc.add","arguments":{"value":"a","size":1}}]}"""
		);

		Assert.AreEqual(
			"InvalidArguments: Command 2 of 2, 'doc.add', cannot run, so no command ran: The command 'doc.add' has no argument 'size'. It takes: value. Use describe_command to read the schema of the arguments.",
			result.Text()
		);

		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	public async Task ListTools_TheSchemaOfRunBatch_StatesTheBoundsTheBridgeChecks()
	{
		await using McpTestHost host = Start(new RecordingMcpBatchDocument());
		McpClient client = await host.ConnectAsync();

		McpClientTool tool = (await client.ListToolsAsync()).Single(candidate => candidate.Name == "run_batch");
		JsonElement properties = tool.JsonSchema.GetProperty("properties");

		Assert.AreEqual(CommandMcpToolSet.MaxBatchCommands, properties.GetProperty("commands").GetProperty("maxItems").GetInt32());
		Assert.AreEqual(CommandMcpToolSet.MaxBatchTitleCharacters, properties.GetProperty("title").GetProperty("maxLength").GetInt32());
	}

	[TestMethod]
	public async Task RunBatch_AsksEachCommandWithTheSameArgumentsOnce_WithTheBatch_BeforeAnythingRuns()
	{
		var document = new RecordingMcpBatchDocument();
		var approvals = new RecordingApprovalCallback { DecideWith = _ => CommandMcpApprovalDecision.AllowOnce };
		await using McpTestHost host = Start(document, approvals.Options());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync(
			"run_batch",
			"""{"preview":true,"commands":[{"id":"doc.add","arguments":{"value":"a"}},{"id":"doc.add","arguments":{"value":"a"}},{"id":"doc.add","arguments":{"value":"b"}},{"id":"doc.count"}]}"""
		);

		Assert.AreNotEqual(true, result.IsError, result.Text());
		Assert.AreSequenceEqual(["doc.add", "doc.add", "doc.count"], approvals.Asks.Select(ask => ask.CommandId));
		Assert.AreSequenceEqual(["\"a\"", "\"b\""], approvals.Asks.Take(2).Select(ask => ask.Arguments?.GetProperty("value").GetRawText()));
		Assert.IsTrue(approvals.Asks.All(ask => ask.Batch is { Preview: true, Runs.Count: 4 }));
	}

	[TestMethod]
	public async Task RunBatch_ACommandAllowedForTheSession_IsNotAskedAgain()
	{
		var document = new RecordingMcpBatchDocument();
		var approvals = new RecordingApprovalCallback();
		await using McpTestHost host = Start(document, approvals.Options());
		McpClient client = await host.ConnectAsync();

		_ = await client.CallAsync("run_command", """{"id":"doc.add","arguments":{"value":"a"}}""");
		CallToolResult result = await client.CallAsync("run_batch", """{"commands":[{"id":"doc.add","arguments":{"value":"b"}}]}""");

		Assert.AreNotEqual(true, result.IsError, result.Text());
		Assert.HasCount(1, approvals.Asks);
		Assert.IsNull(approvals.Asks[0].Batch);
	}

	[TestMethod]
	public async Task RunBatch_ARefusalOfAnyCommand_RunsNone()
	{
		var document = new RecordingMcpBatchDocument();
		var approvals = new RecordingApprovalCallback { Decide = ask => ask.CommandId != "doc.count" };
		await using McpTestHost host = Start(document, approvals.Options());
		McpClient client = await host.ConnectAsync();

		CallToolResult result = await client.CallAsync("run_batch", """{"commands":[{"id":"doc.add","arguments":{"value":"a"}},{"id":"doc.count"}]}""");

		Assert.IsTrue(result.IsError);
		Assert.AreEqual(
			"Refused: The user at the application did not allow the command 'doc.count', so it did not run. Calling it again asks again. No command of the batch ran.",
			result.Text()
		);

		Assert.IsEmpty(document.Values);
		Assert.IsEmpty(host.Ran);
	}

	[TestMethod]
	public async Task RunBatch_ACancellationWhileItWaitsForTheTurn_AnswersCanceledAndRunsNothing()
	{
		var commands = new RecordingMcpCommands();
		var document = new RecordingMcpBatchDocument();
		var runner = new CommandRunner(new CommandCatalog([.. document.Commands(), .. commands.All()]), document.Options());

		using var tools = new CommandMcpToolSet(runner, isExposed: _ => true, options: CommandMcpServerOptions.Default, logger: NullLogger.Instance);

		Task<CallToolResult> holder = CallToolAsync(tools, "run_command", """{"id":"test.hold"}""", CancellationToken.None);
		await TestPolling.UntilAsync(() => commands.HoldStarts == 1, s_timeout);

		using var cancellation = new CancellationTokenSource();
		Task<CallToolResult> waiting = CallToolAsync(tools, "run_batch", """{"commands":[{"id":"doc.add","arguments":{"value":"a"}}]}""", cancellation.Token);

		await Task.Delay(s_quiet);
		await cancellation.CancelAsync();

		CallToolResult canceled = await waiting.WaitAsync(s_timeout);

		Assert.AreEqual(true, canceled.IsError);
		Assert.AreEqual("Canceled: The call was canceled while it waited for the action before it. No command ran.", canceled.Text());

		commands.ReleaseHold();
		_ = await holder.WaitAsync(s_timeout);

		// The turn is free again, so a later batch runs.
		CallToolResult after = await CallToolAsync(tools, "run_batch", """{"commands":[{"id":"doc.add","arguments":{"value":"b"}}]}""", CancellationToken.None);

		Assert.AreNotEqual(true, after.IsError, after.Text());
		Assert.AreSequenceEqual(["b"], document.Values);
	}

	private static async Task<CallToolResult> CallToolAsync(CommandMcpToolSet tools, string tool, string argumentsJson, CancellationToken cancellationToken)
	{
		using var json = JsonDocument.Parse(argumentsJson);

		var request = new CallToolRequestParams
		{
			Name = tool,
			Arguments = json.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.Clone()),
		};

		var approvals = new CommandMcpApprovalGate(
			options: CommandMcpServerOptions.Default,
			logger: NullLogger.Instance,
			turn: new SemaphoreSlim(1, 1),
			cancellationToken: CancellationToken.None
		);

		return await tools.CallToolAsync(request, approvals, clientName: string.Empty, progress: null, cancellationToken);
	}

	private static async Task<CallToolResult> CallOrErrorAsync(McpClient client, string arguments)
	{
		try
		{
			return await client.CallAsync("run_batch", arguments);
		}
		catch (ModelContextProtocol.McpException exception)
		{
			return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = exception.Message }] };
		}
	}
}
