namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	private static CommandDescriptor Margin(Func<string?> check, Action? onRun = null)
	{
		return CommandDescriptor
			.Create<TestCommands.AllOptionalArguments, int>(
				"view.margin",
				CommandKind.Action,

				(arguments, _, _) =>
				{
					onRun?.Invoke();
					return Task.FromResult(arguments.Margin);
				}
			)
			.WithAvailability(check);
	}

	[TestMethod]
	public void Catalog_IsTheCatalogTheRunnerWasCreatedWith()
	{
		var catalog = new CommandCatalog([TestCommands.Rotate(() => [1])]);
		Assert.AreSame(catalog, new CommandRunner(catalog).Catalog);
	}

	[TestMethod]
	public void CanRun_ACommandTheCatalogLacks_IsFalse()
	{
		CommandRunner runner = CreateRunner(null, Margin(() => null));

		Assert.IsFalse(runner.CanRun("view.missing"));
		Assert.IsTrue(runner.CanRun("view.margin"));
	}

	[TestMethod]
	public void CanRun_ACommandThatNeedsArguments_IsFalseWhateverItsCheckSays()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Rotate(() => [1]).WithAvailability(() => null));
		Assert.IsFalse(runner.CanRun("rooms.rotate"));
	}

	[TestMethod]
	public void CanRun_ACommandWithNoCheck_IsTrue()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1)));
		Assert.IsTrue(runner.CanRun("view.reset"));
	}

	[TestMethod]
	public void CanRun_AnswersFromTheCheckEachTime()
	{
		string? reason = "No rooms are selected.";
		CommandRunner runner = CreateRunner(null, Margin(() => reason));

		Assert.IsFalse(runner.CanRun("view.margin"));

		reason = null;

		Assert.IsTrue(runner.CanRun("view.margin"));
	}

	[TestMethod]
	public void CanRun_APresetOfAnUnavailableTarget_IsFalse()
	{
		CommandDescriptor target = TestCommands.Rotate(() => [1]).WithAvailability(() => "No rooms are selected.");

		CommandRunner runner = CreateRunner(
			null,
			CommandDescriptor.Preset("rooms.rotateClockwise", target, new TestCommands.RotateRoomsArguments(-1))
		);

		Assert.IsFalse(runner.CanRun("rooms.rotateClockwise"));
	}

	[TestMethod]
	public async Task CanRun_ACheckThatThrows_IsTrueSoTheRunReportsTheFaultThroughCommandRunCompleted()
	{
		CommandRunner runner = CreateRunner(null, Margin(() => throw new InvalidOperationException("The selection is gone.")));
		var log = new RecordingCommandRunCompletedLog(runner);

		Assert.IsTrue(runner.CanRun("view.margin"));

		runner.Start(TestCommands.Request("view.margin"));
		await log.WaitForAsync(1);

		Assert.AreEqual(CommandRunOutcome.Failed, log.Entries[0].Result.Outcome);
	}

	[TestMethod]
	public void CanRun_NullId_Throws()
	{
		CommandRunner runner = CreateRunner(null, Margin(() => null));
		Assert.ThrowsExactly<ArgumentNullException>(() => runner.CanRun(null!));
	}

	[TestMethod]
	public async Task RunAsync_AnUnavailableCommandWithNoArguments_ReportsTheReasonOpensNoUndoStepAndRunsNoHandler()
	{
		var history = new RecordingUndoHistory();
		int handlerRuns = 0;

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { BeginUndoGroup = history.Factory },
			Margin(() => "Open a document first.", () => handlerRuns++)
		);

		var log = new RecordingCommandRunCompletedLog(runner);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.margin"));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.AreEqual("Open a document first.", result.Message);
		Assert.IsNull(result.Exception);
		Assert.IsEmpty(history.Log);
		Assert.AreEqual(0, handlerRuns);
		Assert.HasCount(1, log.Entries);
		Assert.AreSame(result, log.Entries[0].Result);
	}

	[TestMethod]
	public async Task RunAsync_ACommandWhoseCheckNamesNoReason_RunsItsHandler()
	{
		var history = new RecordingUndoHistory();
		int handlerRuns = 0;

		CommandRunner runner = CreateRunner(new CommandRunnerOptions { BeginUndoGroup = history.Factory }, Margin(() => null, () => handlerRuns++));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.margin"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(1, handlerRuns);
		Assert.AreSequenceEqual(["open view.margin", "close view.margin"], history.Log);
	}

	[TestMethod]
	public async Task RunAsync_ARequestWithArguments_SkipsTheCheckAndTheHandlerDecides()
	{
		int checks = 0;
		int handlerRuns = 0;

		CommandRunner runner = CreateRunner(
			null,

			Margin(
				() =>
				{
					checks++;
					return "Open a document first.";
				},

				() => handlerRuns++
			)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.margin", """{"margin":9}"""));
		CommandRunResult empty = await runner.RunAsync(TestCommands.Request("view.margin", "{}"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual("9", result.Value?.GetRawText());
		Assert.AreEqual(CommandRunOutcome.Completed, empty.Outcome, "A request that names arguments, even none, is not the request of a key.");
		Assert.AreEqual(0, checks);
		Assert.AreEqual(2, handlerRuns);
	}

	[TestMethod]
	public async Task RunAsync_AJsonNullArgument_CountsAsNoArgumentsAndAsksTheCheck()
	{
		int handlerRuns = 0;
		CommandRunner runner = CreateRunner(null, Margin(() => "Open a document first.", () => handlerRuns++));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.margin", "null"));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.AreEqual(0, handlerRuns);
	}

	[TestMethod]
	public async Task RunAsync_ACheckThatThrows_ReportsFailedWithTheCauseOpensNoUndoStepAndRunsNoHandler()
	{
		var history = new RecordingUndoHistory();
		int handlerRuns = 0;
		var cause = new InvalidOperationException("The selection is gone.");

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { BeginUndoGroup = history.Factory },
			Margin(() => throw cause, () => handlerRuns++)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.margin"));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.AreSame(cause, result.Exception);
		Assert.IsNotNull(result.Message);
		Assert.Contains("The selection is gone.", result.Message);
		Assert.IsEmpty(history.Log);
		Assert.AreEqual(0, handlerRuns);
	}

	[TestMethod]
	public async Task RunAsync_APresetOfAnUnavailableTarget_ReportsUnavailableWithNoHandlerRun()
	{
		int handlerRuns = 0;

		CommandDescriptor target = TestCommands
			.WithHandler(
				"rooms.rotate",

				(_, _, _) =>
				{
					handlerRuns++;
					return Task.FromResult(new TestCommands.RoomList([1]));
				}
			)
			.WithAvailability(() => "No rooms are selected.");

		CommandRunner runner = CreateRunner(
			null,
			CommandDescriptor.Preset("rooms.rotateClockwise", target, new TestCommands.RotateRoomsArguments(-1))
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotateClockwise"));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.AreEqual("No rooms are selected.", result.Message);
		Assert.AreEqual(0, handlerRuns);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task RunAsync_ACommandThatAnswersWhenUnavailable_RunsItsHandler_AndASurfaceStillReadsTheReason(bool isPreset)
	{
		int handlerRuns = 0;
		CommandDescriptor command = Margin(() => "Nothing to change.", () => handlerRuns++).WithAnswerWhenUnavailable().WithTitle("Margin");

		if (isPreset)
			command = CommandDescriptor.Preset("view.margin", command, new TestCommands.AllOptionalArguments());

		CommandRunner runner = CreateRunner(null, command);

		Assert.IsFalse(runner.CanRun("view.margin"));
		Assert.AreEqual("Nothing to change.", runner.GetUnavailableReason("view.margin"));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.margin"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(1, handlerRuns);
	}

	[TestMethod]
	public async Task RunAsync_TheCheck_RunsOnTheDispatcherThreadBeforeTheUndoStepOpens()
	{
		using var dispatcher = new FakeThreadDispatcher();
		var history = new RecordingUndoHistory();

		int checkThread = 0;

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { Dispatcher = dispatcher, BeginUndoGroup = history.Factory },

			Margin(() =>
			{
				checkThread = Environment.CurrentManagedThreadId;
				history.Note("check");

				return null;
			})
		);

		CommandRunResult result = await Task.Run(() => runner.RunAsync(TestCommands.Request("view.margin")));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(dispatcher.ThreadId, checkThread);
		Assert.AreSequenceEqual(["check", "open view.margin", "close view.margin"], history.Log);
	}

	[TestMethod]
	public async Task Start_AnUnavailableCommand_ReportsTheReasonThroughCommandRunCompleted()
	{
		CommandRunner runner = CreateRunner(null, Margin(() => "Open a document first."));
		var log = new RecordingCommandRunCompletedLog(runner);

		runner.Start(TestCommands.Request("view.margin"));
		await log.WaitForAsync(1);

		Assert.AreEqual(CommandRunOutcome.Unavailable, log.Entries[0].Result.Outcome);
		Assert.AreEqual("Open a document first.", log.Entries[0].Result.Message);
	}

	[TestMethod]
	public async Task RunAsync_ACanceledTokenWithAnUnavailableCommand_ReportsCanceled()
	{
		CommandRunner runner = CreateRunner(null, Margin(() => "Open a document first."));
		using var cancellation = new CancellationTokenSource();

		await cancellation.CancelAsync();

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.margin"), cancellation.Token);

		Assert.AreEqual(CommandRunOutcome.Canceled, result.Outcome);
	}
}
