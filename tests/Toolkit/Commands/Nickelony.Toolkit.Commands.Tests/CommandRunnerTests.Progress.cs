namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	private static CommandDescriptor ThreeSteps()
	{
		return TestCommands.WithHandler(
			"rooms.compile",

			(_, context, _) =>
			{
				context.Report(0.25, "Compiling the rooms.");
				context.Report(0.5, "Compiling the textures.");
				context.Report(1, "Writing the level.");

				return Task.FromResult(new TestCommands.RoomList([1]));
			}
		);
	}

	[TestMethod]
	public async Task RunWithProgressAsync_WithAProgress_PassesOnEachReportOfTheHandlerInOrder()
	{
		var progress = new RecordingCommandProgress();
		CommandRunner runner = CreateRunner(new CommandRunnerOptions(), ThreeSteps());

		CommandRunResult result = await runner.RunAsync(
			TestCommands.Request("rooms.compile", """{"quarterTurns":1}"""),
			progress,
			CancellationToken.None
		);

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);

		Assert.AreSequenceEqual(
			[
				new CommandProgress(0.25, "Compiling the rooms."),
				new CommandProgress(0.5, "Compiling the textures."),
				new CommandProgress(1, "Writing the level."),
			],

			progress.Reports
		);
	}

	[TestMethod]
	public async Task RunAsync_WithoutAProgress_RunsAHandlerThatReports()
	{
		CommandRunner runner = CreateRunner(new CommandRunnerOptions(), ThreeSteps());

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.compile", """{"quarterTurns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
	}

	[TestMethod]
	public async Task RunAsync_WithATracker_ShowsTheReportsAsTheProgressAndTheStatusLineOfTheOperation()
	{
		var tracker = new OperationTracker();
		List<OperationSnapshot> changes = [];
		tracker.OperationChanged += (object? _, OperationChangedEventArgs e) => changes.Add(e.Operation);

		CommandRunner runner = CreateRunner(new CommandRunnerOptions { OperationTracker = tracker }, ThreeSteps());

		await runner.RunAsync(TestCommands.Request("rooms.compile", """{"quarterTurns":1}"""));

		OperationSnapshot[] running = [.. changes.Where(change => change.State == OperationState.Running && change.Fraction is not null)];

		Assert.AreSequenceEqual([0.25, 0.5, 1], [.. running.Select(change => change.Fraction!.Value)]);
		Assert.AreEqual("Compiling the textures.", running[1].Message);
	}

	[TestMethod]
	public async Task RunWithProgressAsync_WithATrackerAndAProgress_FeedsBoth()
	{
		var tracker = new OperationTracker();
		var progress = new RecordingCommandProgress();

		List<double?> fractions = [];
		tracker.OperationChanged += (object? _, OperationChangedEventArgs e) => fractions.Add(e.Operation.Fraction);

		CommandRunner runner = CreateRunner(new CommandRunnerOptions { OperationTracker = tracker }, ThreeSteps());

		await runner.RunAsync(TestCommands.Request("rooms.compile", """{"quarterTurns":1}"""), progress, CancellationToken.None);

		Assert.HasCount(3, progress.Reports);
		Assert.Contains(0.5, fractions);
	}

	[TestMethod]
	public async Task RunWithProgressAsync_AProgressThatThrows_DoesNotFailTheRun()
	{
		CommandRunner runner = CreateRunner(new CommandRunnerOptions(), ThreeSteps());

		CommandRunResult result = await runner.RunAsync(
			TestCommands.Request("rooms.compile", """{"quarterTurns":1}"""),
			new ThrowingCommandProgress(),
			CancellationToken.None
		);

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
	}

	[TestMethod]
	public void RunWithProgressAsync_ANullProgress_ThrowsArgumentNull()
	{
		CommandRunner runner = CreateRunner(new CommandRunnerOptions(), ThreeSteps());

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			runner.RunAsync(TestCommands.Request("rooms.compile"), null!, CancellationToken.None)
		);
	}
}
