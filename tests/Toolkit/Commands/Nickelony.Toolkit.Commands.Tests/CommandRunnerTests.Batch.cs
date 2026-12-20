namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	private static CommandRunRequest Add(string value, bool yields = false) =>
		CommandRunRequest.Create("doc.add", new RecordingBatchDocument.AddArguments(value, yields));

	private static CommandRunner CreateBatchRunner(RecordingBatchDocument document, CommandRunnerOptions? options = null, params CommandDescriptor[] more) =>
		CreateRunner(
			(options ?? CommandRunnerOptions.Default) with
			{
				BeginBatchUndo = document.Factory,
				BeginUndoGroup = options?.BeginUndoGroup ?? new RecordingUndoHistory().Factory,
			},
			[document.CreateAdd(), document.CreateCount(), .. more]
		);

	private static CommandDescriptor Failing(string id, Exception exception) =>
		TestCommands.Parameterless(id, (_, _) => Task.FromException<int>(exception));

	[TestMethod]
	public void CommandBatchRequest_RefusesNoRunsAndANullRun()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandBatchRequest(null!));
		Assert.ThrowsExactly<ArgumentException>(() => new CommandBatchRequest([]));
		Assert.ThrowsExactly<ArgumentException>(() => new CommandBatchRequest([Add("a"), null!]));
	}

	[TestMethod]
	public void CommandBatchRequest_CopiesTheRuns()
	{
		List<CommandRunRequest> runs = [Add("a")];
		var request = new CommandBatchRequest(runs);

		runs.Add(Add("b"));

		Assert.HasCount(1, request.Runs);
		Assert.IsNull(request.Title);
		Assert.IsFalse(request.Preview);
	}

	[TestMethod]
	public void RunBatchAsync_NullArguments_Throw()
	{
		CommandRunner runner = CreateRunner(options: null);

		Assert.ThrowsExactly<ArgumentNullException>(() => runner.RunBatchAsync(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => runner.RunBatchAsync(new CommandBatchRequest([Add("a")]), null!, CancellationToken.None));
	}

	[TestMethod]
	public void SupportsBatches_FollowsBeginBatchUndo()
	{
		Assert.IsFalse(CreateRunner(options: null).SupportsBatches);
		Assert.IsTrue(CreateBatchRunner(new RecordingBatchDocument()).SupportsBatches);
	}

	[TestMethod]
	public async Task RunBatchAsync_WithoutBeginUndoGroup_IsUnavailable_BecauseAnActionThatKeepsNoStepCouldNotBeTold()
	{
		var document = new RecordingBatchDocument();
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { BeginBatchUndo = document.Factory }, document.CreateAdd());

		CommandBatchResult result = await runner.RunBatchAsync(new CommandBatchRequest([Add("a")]));

		Assert.IsFalse(runner.SupportsBatches);
		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		StringAssert.Contains(result.Message, "keeps no undo history that can take a batch back");
		Assert.IsEmpty(document.Log, "No step opened.");
		Assert.IsEmpty(document.Values);
	}

	[TestMethod]
	public async Task RunBatchAsync_KeepsEveryRunAsOneStepAndAnswersEachRun()
	{
		var document = new RecordingBatchDocument();
		CommandRunner runner = CreateBatchRunner(document);

		CommandBatchResult result = await runner.RunBatchAsync(new CommandBatchRequest([Add("a"), Add("b")]));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(CommandBatchRevertOutcome.None, result.Revert);
		Assert.IsNull(result.FailedRunIndex);
		Assert.IsNull(result.Message);

		Assert.AreSequenceEqual([1, 2], [.. result.Runs.Select(run => run.ReadValue<int>())]);
		Assert.AreSequenceEqual(["a", "b"], document.Values);
		Assert.AreSequenceEqual(["Add value"], document.KeptSteps, "The two runs are one step, named after their one command.");
	}

	[TestMethod]
	public async Task RunBatchAsync_NamesTheStepByItsTitleOrByItsFirstCommandAndTheCountOfTheOthers()
	{
		var document = new RecordingBatchDocument();
		CommandDescriptor clear = TestCommands.Parameterless("doc.clear", (_, _) => Task.FromResult(0)).WithTitle("Clear values...");
		CommandRunner runner = CreateBatchRunner(document, options: null, clear);

		_ = await runner.RunBatchAsync(new CommandBatchRequest([Add("a"), TestCommands.Request("doc.clear"), TestCommands.Request("doc.count")]));
		_ = await runner.RunBatchAsync(new CommandBatchRequest([TestCommands.Request("doc.clear")]));
		_ = await runner.RunBatchAsync(new CommandBatchRequest([Add("b")]) { Title = "Fill the list" });
		_ = await runner.RunBatchAsync(new CommandBatchRequest([Add("c")]) { Title = "  " });
		_ = await runner.RunBatchAsync(new CommandBatchRequest([TestCommands.Request("doc.count")]));

		Assert.AreSequenceEqual(
			["open Add value and 1 more", "open Clear values", "open Fill the list", "open Add value", "open Count values"],
			[.. document.Log.Where(line => line.StartsWith("open", StringComparison.Ordinal))],
			"A query changes nothing the step holds, so it names a step only in a batch of queries, and a blank title is none."
		);
	}

	[TestMethod]
	public async Task RunBatchAsync_WhenARunFails_TakesBackTheRunsBeforeItAndRunsNoMore()
	{
		var document = new RecordingBatchDocument();
		InvalidOperationException failure = new("The disk is full.");
		CommandRunner runner = CreateBatchRunner(document, options: null, Failing("doc.save", failure));

		CommandBatchResult result = await runner.RunBatchAsync(new CommandBatchRequest([Add("a"), TestCommands.Request("doc.save"), Add("c")]));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.AreEqual(1, result.FailedRunIndex);
		Assert.AreEqual(CommandBatchRevertOutcome.Reverted, result.Revert);
		Assert.AreSame(failure, result.Exception);
		Assert.HasCount(2, result.Runs, "The third run never started.");
		Assert.AreEqual("Command 2 of 3, 'doc.save', ended as Failed: The disk is full. The batch took back the commands before it, so nothing changed.", result.Message);

		Assert.IsEmpty(document.Values);
		Assert.IsEmpty(document.KeptSteps);
		Assert.AreSequenceEqual(["open Add value and 1 more", "revert Add value and 1 more", "dispose Add value and 1 more"], document.Log);
	}

	[TestMethod]
	public async Task RunBatchAsync_WhenTheFirstRunIsUnavailable_SaysThatNothingChanged()
	{
		var document = new RecordingBatchDocument();
		CommandDescriptor locked = TestCommands.Parameterless("doc.lock", (_, _) => throw new CommandUnavailableException("The document is read-only."));
		CommandRunner runner = CreateBatchRunner(document, options: null, locked);

		CommandBatchResult result = await runner.RunBatchAsync(new CommandBatchRequest([TestCommands.Request("doc.lock"), Add("b")]));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.AreEqual(0, result.FailedRunIndex);
		Assert.AreEqual("Command 1 of 2, 'doc.lock', ended as Unavailable: The document is read-only. Nothing changed.", result.Message);
		Assert.IsEmpty(document.Values);
	}

	[TestMethod]
	public async Task RunBatchAsync_APreview_AnswersEveryRunAndTakesTheBatchBack()
	{
		var document = new RecordingBatchDocument();
		document.Add("kept before");

		CommandRunner runner = CreateBatchRunner(document);

		CommandBatchResult result = await runner.RunBatchAsync(
			new CommandBatchRequest([Add("a"), Add("b"), TestCommands.Request("doc.count")]) { Preview = true }
		);

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(CommandBatchRevertOutcome.Reverted, result.Revert);
		Assert.IsNull(result.FailedRunIndex);
		Assert.AreEqual("The preview ran every command and took the changes back, so nothing changed.", result.Message);

		Assert.AreEqual(3, result.Runs[2].ReadValue<int>(), "The query read the state that the runs before it left.");
		Assert.AreSequenceEqual(["kept before"], document.Values);
		Assert.AreSequenceEqual(["kept before"], document.KeptSteps);
	}

	[TestMethod]
	public async Task RunBatchAsync_ARequestThatNamesNoCommand_RunsNothingAndOpensNoStep()
	{
		var document = new RecordingBatchDocument();
		CommandRunner runner = CreateBatchRunner(document);
		var completed = new RecordingCommandRunCompletedLog(runner);

		CommandBatchResult result = await runner.RunBatchAsync(new CommandBatchRequest([Add("a"), TestCommands.Request("doc.missing")]));

		Assert.AreEqual(CommandRunOutcome.NotFound, result.Outcome);
		Assert.AreEqual(1, result.FailedRunIndex);
		Assert.AreEqual(CommandBatchRevertOutcome.None, result.Revert);
		Assert.IsEmpty(result.Runs);
		Assert.AreEqual("Command 2 of 2, 'doc.missing', cannot run, so no command ran: No command has the id 'doc.missing'.", result.Message);

		Assert.IsEmpty(document.Values);
		Assert.IsEmpty(document.Log);
		Assert.IsEmpty(completed.Entries);
	}

	[TestMethod]
	public async Task RunBatchAsync_ArgumentsThatDoNotBind_RunNothing()
	{
		var document = new RecordingBatchDocument();
		CommandRunner runner = CreateBatchRunner(document);

		CommandBatchResult result = await runner.RunBatchAsync(
			new CommandBatchRequest([Add("a"), TestCommands.Request("doc.add", """{"value":"b","color":"red"}""")])
		);

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.AreEqual(1, result.FailedRunIndex);
		StringAssert.StartsWith(result.Message, "Command 2 of 2, 'doc.add', cannot run, so no command ran:");
		Assert.IsEmpty(document.Values);
	}

	[TestMethod]
	public async Task RunBatchAsync_WithoutBeginBatchUndo_IsUnavailableAndRunsNothing()
	{
		var document = new RecordingBatchDocument();
		CommandRunner runner = CreateRunner(options: null, document.CreateAdd());

		CommandBatchResult result = await runner.RunBatchAsync(new CommandBatchRequest([Add("a")]));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.IsNull(result.FailedRunIndex);
		StringAssert.Contains(result.Message, "keeps no undo history that can take a batch back");
		Assert.IsEmpty(document.Values);
	}

	[TestMethod]
	public async Task RunBatchAsync_WhenTheHostOpensNoStep_IsUnavailableAndRunsNothing()
	{
		var document = new RecordingBatchDocument { OpensNothing = true };
		CommandRunner runner = CreateBatchRunner(document);

		CommandBatchResult result = await runner.RunBatchAsync(new CommandBatchRequest([Add("a")]));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.IsEmpty(document.Values);
	}

	[TestMethod]
	public async Task RunBatchAsync_WhenTheStepCannotOpen_FailsAndRunsNothing()
	{
		InvalidOperationException failure = new("The history is locked.");
		var document = new RecordingBatchDocument { FailureOnOpen = failure };
		CommandRunner runner = CreateBatchRunner(document);

		CommandBatchResult result = await runner.RunBatchAsync(new CommandBatchRequest([Add("a")]));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.AreSame(failure, result.Exception);
		Assert.IsEmpty(document.Values);
	}

	[TestMethod]
	public async Task RunBatchAsync_WhenTheRevertFails_SaysThatTheChangesMayRemain()
	{
		InvalidOperationException failure = new("The entry is gone.");
		var document = new RecordingBatchDocument { FailureOnRevert = failure };
		CommandRunner runner = CreateBatchRunner(document, options: null, Failing("doc.save", new IOException("The disk is full.")));

		CommandBatchResult failed = await runner.RunBatchAsync(new CommandBatchRequest([Add("a"), TestCommands.Request("doc.save")]));

		Assert.AreEqual(CommandRunOutcome.Failed, failed.Outcome);
		Assert.AreEqual(CommandBatchRevertOutcome.Failed, failed.Revert);
		Assert.AreEqual(1, failed.FailedRunIndex);
		Assert.IsInstanceOfType<AggregateException>(failed.Exception);
		StringAssert.EndsWith(failed.Message, "Taking back the commands before it failed, so their changes may remain: The entry is gone.");

		CommandBatchResult preview = await runner.RunBatchAsync(new CommandBatchRequest([Add("b")]) { Preview = true });

		Assert.AreEqual(CommandRunOutcome.Failed, preview.Outcome);
		Assert.AreEqual(CommandBatchRevertOutcome.Failed, preview.Revert);
		Assert.IsNull(preview.FailedRunIndex);
		Assert.AreSame(failure, preview.Exception);
	}

	[TestMethod]
	public async Task RunBatchAsync_WhenTheStepRefusesTheRevert_SaysThatNothingWasTakenBack()
	{
		IOException diskFull = new("The disk is full.");
		var document = new RecordingBatchDocument { FailureOnRevert = new CommandUndoRefusedException("Another change reached the history.") };
		CommandRunner runner = CreateBatchRunner(document, options: null, Failing("doc.save", diskFull));

		CommandBatchResult failed = await runner.RunBatchAsync(new CommandBatchRequest([Add("a"), TestCommands.Request("doc.save")]));

		Assert.AreEqual(CommandRunOutcome.Failed, failed.Outcome);
		Assert.AreEqual(CommandBatchRevertOutcome.Refused, failed.Revert);
		Assert.AreEqual(1, failed.FailedRunIndex);
		Assert.AreSame(diskFull, failed.Exception, "The refusal is no fault, so only the failing run carries an exception.");
		StringAssert.EndsWith(
			failed.Message,
			"The batch took none of its changes back, so the document still holds them, and the undo step keeps what it holds as it keeps a "
				+ "kept batch: Another change reached the history."
		);

		CommandBatchResult preview = await runner.RunBatchAsync(new CommandBatchRequest([Add("b")]) { Preview = true });

		Assert.AreEqual(CommandRunOutcome.Failed, preview.Outcome);
		Assert.AreEqual(CommandBatchRevertOutcome.Refused, preview.Revert);
		Assert.IsNull(preview.Exception);
		Assert.AreEqual(
			"The preview ran every command, but it took none of the changes back, so the document still holds them, and the undo step "
				+ "keeps what it holds as it keeps a kept batch: Another change reached the history.",
			preview.Message
		);
	}

	[TestMethod]
	[DataRow("Part of \"Add a\" could not be taken back, because a history was cleared. The rest was taken back.", DisplayName = "Part dropped")]
	[DataRow("\"Add a\" could not be taken back, because a history was cleared.", DisplayName = "All dropped")]
	public async Task RunBatchAsync_WhenTheStepTakesBackOnlyPart_SaysThatTheRestStaysAndNeverThatItWasReverted(string reason)
	{
		IOException diskFull = new("The disk is full.");
		var document = new RecordingBatchDocument { FailureOnRevert = new CommandUndoIncompleteException(reason) };
		CommandRunner runner = CreateBatchRunner(document, options: null, Failing("doc.save", diskFull));

		CommandBatchResult failed = await runner.RunBatchAsync(new CommandBatchRequest([Add("a"), TestCommands.Request("doc.save")]));

		Assert.AreEqual(CommandRunOutcome.Failed, failed.Outcome);
		Assert.AreEqual(CommandBatchRevertOutcome.Incomplete, failed.Revert, "Part of the changes stays, so the batch was not taken back.");
		Assert.AreEqual(1, failed.FailedRunIndex);
		Assert.AreSame(diskFull, failed.Exception, "The lost part is no fault of the batch, so only the failing run carries an exception.");
		StringAssert.EndsWith(
			failed.Message,
			$"The batch could not take back all of its changes, so what it could not take back stays with no step to undo: {reason}"
		);

		CommandBatchResult preview = await runner.RunBatchAsync(new CommandBatchRequest([Add("b")]) { Preview = true });

		Assert.AreEqual(CommandRunOutcome.Failed, preview.Outcome);
		Assert.AreEqual(CommandBatchRevertOutcome.Incomplete, preview.Revert);
		Assert.IsNull(preview.Exception);
		Assert.AreEqual(
			"The preview ran every command, but it could not take back all of the changes, "
				+ $"so what it could not take back stays with no step to undo: {reason}",
			preview.Message
		);
	}

	[TestMethod]
	public async Task RunBatchAsync_ACanceledToken_RunsNothing_AndACancellationDuringTheBatchTakesItBack()
	{
		var document = new RecordingBatchDocument();
		CommandRunner runner = CreateBatchRunner(document);

		CommandBatchResult early = await runner.RunBatchAsync(new CommandBatchRequest([Add("a")]), new CancellationToken(canceled: true));

		Assert.AreEqual(CommandRunOutcome.Canceled, early.Outcome);
		Assert.IsEmpty(document.Log);

		using var cancellation = new CancellationTokenSource();
		CommandDescriptor stop = TestCommands.Parameterless(
			"doc.stop",
			(_, _) =>
			{
				cancellation.Cancel();
				return Task.FromResult(0);
			}
		);

		runner = CreateBatchRunner(document, options: null, stop);

		CommandBatchResult result = await runner.RunBatchAsync(
			new CommandBatchRequest([Add("a"), TestCommands.Request("doc.stop"), Add("c")]),
			cancellation.Token
		);

		Assert.AreEqual(CommandRunOutcome.Canceled, result.Outcome);
		Assert.AreEqual(2, result.FailedRunIndex);
		Assert.AreEqual(CommandBatchRevertOutcome.Reverted, result.Revert);
		Assert.IsEmpty(document.Values);
	}

	[TestMethod]
	public async Task RunBatchAsync_AnActionThatOptsOutOfTheUndoGroup_EndsTheBatch()
	{
		var document = new RecordingBatchDocument();

		CommandDescriptor undo = TestCommands.Parameterless("edit.undo", (_, _) => Task.FromResult(0)).WithTitle("Undo");

		CommandRunner runner = CreateBatchRunner(
			document,
			new CommandRunnerOptions { BeginUndoGroup = descriptor => descriptor.Id == "edit.undo" ? null : new RecordingUndoHistory().Factory(descriptor) },
			undo
		);

		CommandBatchResult result = await runner.RunBatchAsync(new CommandBatchRequest([Add("a"), TestCommands.Request("edit.undo")]));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.AreEqual(1, result.FailedRunIndex);
		StringAssert.Contains(result.Message, "'Undo' keeps no undo step, so a batch cannot take it back.");
		Assert.IsEmpty(document.Values);

		Assert.AreEqual(CommandRunOutcome.Completed, (await runner.RunAsync(TestCommands.Request("edit.undo"))).Outcome, "Alone, the command runs.");
	}

	[TestMethod]
	public async Task RunBatchAsync_TheGroupOfEachRunOpensInsideTheStepOfTheBatch()
	{
		var document = new RecordingBatchDocument();
		var history = new RecordingUndoHistory();
		CommandRunner runner = CreateBatchRunner(document, new CommandRunnerOptions { BeginUndoGroup = history.Factory });

		_ = await runner.RunBatchAsync(new CommandBatchRequest([Add("a"), TestCommands.Request("doc.count"), Add("b")]));

		Assert.AreSequenceEqual(["open doc.add", "close doc.add", "open doc.add", "close doc.add"], history.Log, "A query opens no group.");
		Assert.AreSequenceEqual(["Add value"], document.KeptSteps);
	}

	[TestMethod]
	public async Task RunBatchAsync_RaisesEachRunWithItsBatch()
	{
		var document = new RecordingBatchDocument();
		CommandRunner runner = CreateBatchRunner(document);
		List<string> events = [];
		CommandBatchRequest request = new([Add("a"), TestCommands.Request("doc.count")]) { Preview = true };

		runner.CommandRunCompleted += (_, e) => events.Add($"run {e.Request.CommandId} {ReferenceEquals(e.Batch, request)}");

		CommandBatchResult result = await runner.RunBatchAsync(request);
		await runner.RunAsync(TestCommands.Request("doc.count"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(CommandBatchRevertOutcome.Reverted, result.Revert);
		Assert.AreSequenceEqual(["run doc.add True", "run doc.count True", "run doc.count False"], events);
	}

	[TestMethod]
	public async Task RunBatchAsync_ARunSubscriberThatThrows_ChangesNoResultAndIsReported()
	{
		List<Exception> faults = [];
		var document = new RecordingBatchDocument();
		CommandRunner runner = CreateBatchRunner(document, new CommandRunnerOptions { ReportFault = faults.Add });
		InvalidOperationException failure = new("The subscriber broke.");

		runner.CommandRunCompleted += (_, _) => throw failure;

		CommandBatchResult result = await runner.RunBatchAsync(new CommandBatchRequest([Add("a")]));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreSequenceEqual(["Add value"], document.KeptSteps);
		Assert.HasCount(1, faults);
		Assert.AreSame(failure, faults[0]);
	}

	[TestMethod]
	public async Task RunBatchAsync_WithADispatcherThatSharesOneContext_KeepsTheStepOutOfItsOtherCallbacks()
	{
		// The dispatcher runs every callback in the context of its thread, as a custom loop does, so a step set there would reach the next callback.
		using var dispatcher = new FakeThreadDispatcher();
		var document = new RecordingBatchDocument();
		var waitStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		CommandDescriptor wait = CommandDescriptor.CreateWithoutResult(
			"doc.wait",
			CommandKind.Action,

			async (_, _) =>
			{
				waitStarted.SetResult();
				await release.Task;
			}
		);

		CommandRunner runner = CreateBatchRunner(document, new CommandRunnerOptions { Dispatcher = dispatcher }, wait);

		Task<CommandBatchResult> batch = Task.Run(
			() => runner.RunBatchAsync(new CommandBatchRequest([Add("a"), new CommandRunRequest("doc.wait")]) { Preview = true })
		);

		await waitStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
		await dispatcher.InvokeAsync(() => document.Add("user"));
		release.SetResult();

		CommandBatchResult result = await batch.WaitAsync(TimeSpan.FromSeconds(10));

		Assert.AreEqual(CommandBatchRevertOutcome.Reverted, result.Revert, result.Message);
		Assert.AreSequenceEqual(["user"], document.Values, "The edit of the user did not join the batch, so the revert left it.");
		Assert.AreSequenceEqual(["user"], document.KeptSteps);
	}

	[TestMethod]
	public async Task RunBatchAsync_WithADispatcher_OpensRunsAndClosesTheStepOnItsThread_AndARunThatAwaitsStaysInTheStep()
	{
		// The dispatcher keeps the context of each call apart, as WPF does, so the step reaches a run only through the context of the batch.
		using var dispatcher = new FakeThreadDispatcher { RunsInCallerContext = true };
		var document = new RecordingBatchDocument();

		CommandRunner runner = CreateBatchRunner(document, new CommandRunnerOptions { Dispatcher = dispatcher });

		CommandBatchResult kept = await Task.Run(() => runner.RunBatchAsync(new CommandBatchRequest([Add("a", yields: true), Add("b", yields: true)])));

		Assert.AreEqual(CommandRunOutcome.Completed, kept.Outcome);
		Assert.AreSequenceEqual(["Add value"], document.KeptSteps, "The runs joined the step after their awaits.");
		Assert.AreEqual(dispatcher.ThreadId, document.OpenedOnThread);
		Assert.AreEqual(dispatcher.ThreadId, document.DisposedOnThread);

		CommandBatchResult preview = await Task.Run(
			() => runner.RunBatchAsync(new CommandBatchRequest([Add("c", yields: true)]) { Preview = true })
		);

		Assert.AreEqual(CommandBatchRevertOutcome.Reverted, preview.Revert);
		Assert.AreEqual(dispatcher.ThreadId, document.RevertedOnThread);
		Assert.AreSequenceEqual(["a", "b"], document.Values);
	}

	[TestMethod]
	public async Task RunBatchAsync_WithProgress_PassesOnTheReportsOfEveryRun()
	{
		var document = new RecordingBatchDocument();

		CommandDescriptor report = TestCommands.Parameterless(
			"doc.report",
			(context, _) =>
			{
				context.Report(0.5, "Halfway");
				return Task.FromResult(0);
			}
		);

		CommandRunner runner = CreateBatchRunner(document, options: null, report);
		var progress = new RecordingCommandProgress();

		CommandBatchResult result = await runner.RunBatchAsync(
			new CommandBatchRequest([TestCommands.Request("doc.report"), TestCommands.Request("doc.report")]),
			progress,
			CancellationToken.None
		);

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.HasCount(2, progress.Reports);
	}
}
