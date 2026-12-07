namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	private static CommandDescriptor Expand(Func<bool> isSupported, Action? onRun = null)
	{
		return TestCommands
			.Parameterless(
				"selection.expand",

				(_, _) =>
				{
					onRun?.Invoke();
					return Task.FromResult(1);
				}
			)
			.WithTitle("Expand Selection")
			.WithSupport(isSupported);
	}

	[TestMethod]
	public void IsSupported_ACommandWithNoCheck_IsTrue()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1)));
		Assert.IsTrue(runner.IsSupported("view.reset"));
	}

	[TestMethod]
	public void IsSupported_AnswersFromTheCheckEachTime()
	{
		bool supported = false;
		CommandRunner runner = CreateRunner(null, Expand(() => supported));

		Assert.IsFalse(runner.IsSupported("selection.expand"));

		supported = true;

		Assert.IsTrue(runner.IsSupported("selection.expand"));
	}

	[TestMethod]
	public void IsSupported_ACommandTheCatalogLacks_IsFalse()
	{
		CommandRunner runner = CreateRunner(null, Expand(() => true));
		Assert.IsFalse(runner.IsSupported("selection.missing"));
	}

	[TestMethod]
	public void IsSupported_ACheckThatThrows_IsTrueSoTheRunReportsTheFault()
	{
		CommandRunner runner = CreateRunner(null, Expand(() => throw new InvalidOperationException("The language is gone.")));
		Assert.IsTrue(runner.IsSupported("selection.expand"));
	}

	[TestMethod]
	public void IsSupported_NullId_Throws()
	{
		CommandRunner runner = CreateRunner(null, Expand(() => true));
		Assert.ThrowsExactly<ArgumentNullException>(() => runner.IsSupported(null!));
	}

	[TestMethod]
	public void IsSupported_AnUnavailableCommand_IsStillSupported()
	{
		CommandRunner runner = CreateRunner(null, Margin(() => "No rooms are selected."));

		Assert.IsTrue(runner.IsSupported("view.margin"));
		Assert.IsFalse(runner.CanRun("view.margin"));
	}

	[TestMethod]
	public void CanRun_AnUnsupportedCommand_IsFalseAndNamesAReasonSoAKeyDoesNotRunIt()
	{
		CommandRunner runner = CreateRunner(null, Expand(() => false));

		Assert.IsFalse(runner.CanRun("selection.expand"));
		Assert.AreEqual("'Expand Selection' is not supported here.", runner.GetUnavailableReason("selection.expand"));
	}

	[TestMethod]
	public void CanRun_ASupportedCommand_FollowsItsAvailabilityCheck()
	{
		string? reason = "Nothing is selected.";

		CommandRunner runner = CreateRunner(null, Expand(() => true).WithAvailability(() => reason));

		Assert.IsFalse(runner.CanRun("selection.expand"));
		Assert.AreEqual(reason, runner.GetUnavailableReason("selection.expand"));

		reason = null;

		Assert.IsTrue(runner.CanRun("selection.expand"));
	}

	[TestMethod]
	public void CanRun_APresetOfAnUnsupportedTarget_IsFalse()
	{
		CommandDescriptor target = TestCommands.Rotate(() => [1]).WithSupport(() => false);

		CommandRunner runner = CreateRunner(
			null,
			CommandDescriptor.Preset("rooms.rotateClockwise", target, new TestCommands.RotateRoomsArguments(-1))
		);

		Assert.IsFalse(runner.IsSupported("rooms.rotateClockwise"));
		Assert.IsFalse(runner.CanRun("rooms.rotateClockwise"));
	}

	[TestMethod]
	public async Task RunAsync_AnUnsupportedCommandWithNoArguments_EndsAsUnavailableOpensNoUndoStepAndRunsNoHandler()
	{
		var history = new RecordingUndoHistory();
		int handlerRuns = 0;

		CommandRunner runner = CreateRunner(new CommandRunnerOptions { BeginUndoGroup = history.Factory }, Expand(() => false, () => handlerRuns++));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("selection.expand"));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.AreEqual("'Expand Selection' is not supported here.", result.Message);
		Assert.IsEmpty(history.Log);
		Assert.AreEqual(0, handlerRuns);
	}

	[TestMethod]
	public async Task RunAsync_ACommandThatBecomesSupported_RunsItsHandler()
	{
		bool supported = false;
		int handlerRuns = 0;

		CommandRunner runner = CreateRunner(null, Expand(() => supported, () => handlerRuns++));

		Assert.AreEqual(CommandRunOutcome.Unavailable, (await runner.RunAsync(TestCommands.Request("selection.expand"))).Outcome);

		supported = true;

		Assert.AreEqual(CommandRunOutcome.Completed, (await runner.RunAsync(TestCommands.Request("selection.expand"))).Outcome);
		Assert.AreEqual(1, handlerRuns);
	}

	[TestMethod]
	public async Task RunAsync_ASupportCheckThatThrows_ReportsFailedWithTheCauseAndRunsNoHandler()
	{
		int handlerRuns = 0;
		var cause = new InvalidOperationException("The language is gone.");

		CommandRunner runner = CreateRunner(null, Expand(() => throw cause, () => handlerRuns++));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("selection.expand"));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.AreSame(cause, result.Exception);
		Assert.AreEqual(0, handlerRuns);
	}

	[TestMethod]
	public async Task RunAsync_ARequestWithRealArguments_SkipsTheSupportCheckAndTheHandlerDecides()
	{
		int checks = 0;
		int handlerRuns = 0;

		CommandRunner runner = CreateRunner(
			null,

			Margin(() => null, () => handlerRuns++)
				.WithSupport(() =>
				{
					checks++;
					return false;
				})
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.margin", """{"margin":9}"""));
		CommandRunResult empty = await runner.RunAsync(TestCommands.Request("view.margin", "{}"));
		CommandRunResult bare = await runner.RunAsync(TestCommands.Request("view.margin"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(CommandRunOutcome.Completed, empty.Outcome, "An empty object is arguments for a command whose schema has members.");
		Assert.AreEqual(CommandRunOutcome.Unavailable, bare.Outcome);
		Assert.AreEqual(2, handlerRuns);
		Assert.AreEqual(1, checks, "Only the request with no arguments asks the check.");
	}

	[TestMethod]
	public async Task RunAsync_AnEmptyObjectForACommandWithNoMembers_IsCheckedLikeARequestWithNoArguments()
	{
		int handlerRuns = 0;

		CommandRunner runner = CreateRunner(
			null,
			Expand(() => false, () => handlerRuns++),
			TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1)).WithAvailability(() => "Open a document first.")
		);

		CommandRunResult unsupported = await runner.RunAsync(TestCommands.Request("selection.expand", "{}"));
		CommandRunResult unavailable = await runner.RunAsync(TestCommands.Request("view.reset", "{}"));

		Assert.AreEqual(CommandRunOutcome.Unavailable, unsupported.Outcome);
		Assert.AreEqual("'Expand Selection' is not supported here.", unsupported.Message);
		Assert.AreEqual(CommandRunOutcome.Unavailable, unavailable.Outcome);
		Assert.AreEqual("Open a document first.", unavailable.Message);
		Assert.AreEqual(0, handlerRuns);
	}

	[TestMethod]
	public async Task RunAsync_AnEmptyObjectForAPreset_IsCheckedAndAMemberStillFailsToBind()
	{
		CommandDescriptor target = TestCommands.Rotate(() => [1]).WithSupport(() => false);

		CommandRunner runner = CreateRunner(
			null,
			CommandDescriptor.Preset("rooms.rotateClockwise", target, new TestCommands.RotateRoomsArguments(-1))
		);

		CommandRunResult empty = await runner.RunAsync(TestCommands.Request("rooms.rotateClockwise", "{}"));
		CommandRunResult member = await runner.RunAsync(TestCommands.Request("rooms.rotateClockwise", """{"turns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Unavailable, empty.Outcome);
		Assert.AreEqual(CommandRunOutcome.InvalidArguments, member.Outcome, "A preset takes no members, so a member is refused before any check.");
	}

	[TestMethod]
	public void GetAvailabilityState_AgreesWithTheThreeQuestionsAndAsksEachCheckOnce()
	{
		int supportChecks = 0;
		int availabilityChecks = 0;

		CommandRunner runner = CreateRunner(
			null,

			Expand(() =>
				{
					supportChecks++;
					return true;
				})
				.WithAvailability(() =>
				{
					availabilityChecks++;
					return "Nothing is selected.";
				})
		);

		CommandAvailabilityState state = runner.GetAvailabilityState("selection.expand");

		Assert.IsTrue(state.IsSupported);
		Assert.IsFalse(state.CanRun);
		Assert.AreEqual("Nothing is selected.", state.UnavailableReason);
		Assert.AreEqual(1, supportChecks);
		Assert.AreEqual(1, availabilityChecks);
		Assert.AreEqual(runner.IsSupported("selection.expand"), state.IsSupported);
		Assert.AreEqual(runner.CanRun("selection.expand"), state.CanRun);
		Assert.AreEqual(runner.GetUnavailableReason("selection.expand"), state.UnavailableReason);
	}

	[TestMethod]
	public void GetAvailabilityState_AnUnsupportedCommandAsksNoAvailabilityCheck_AndAMissingOneIsNeitherSupportedNorRunnable()
	{
		int availabilityChecks = 0;

		CommandRunner runner = CreateRunner(
			null,

			Expand(() => false)
				.WithAvailability(() =>
				{
					availabilityChecks++;
					return null;
				})
		);

		CommandAvailabilityState unsupported = runner.GetAvailabilityState("selection.expand");
		CommandAvailabilityState missing = runner.GetAvailabilityState("selection.missing");

		Assert.IsFalse(unsupported.IsSupported);
		Assert.IsFalse(unsupported.CanRun);
		Assert.AreEqual("'Expand Selection' is not supported here.", unsupported.UnavailableReason);
		Assert.AreEqual(0, availabilityChecks);
		Assert.AreEqual(default, missing);
		Assert.ThrowsExactly<ArgumentNullException>(() => runner.GetAvailabilityState(null!));
	}

	[TestMethod]
	public void GetAvailabilityState_ACommandThatNeedsArguments_CannotRunWhateverItsChecksSay()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Rotate(() => [1]).WithSupport(() => true));

		CommandAvailabilityState state = runner.GetAvailabilityState("rooms.rotate");

		Assert.IsTrue(state.IsSupported);
		Assert.IsFalse(state.CanRun);
		Assert.IsNull(state.UnavailableReason);
	}

	[TestMethod]
	public void WithSupport_NullCheck_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1)).WithSupport(null!));

	[TestMethod]
	public void WithSupport_ReturnsACopyThatKeepsEveryOtherMember_AndACopyWithoutItIsSupported()
	{
		CommandDescriptor original = TestCommands
			.Parameterless("view.reset", (_, _) => Task.FromResult(1))
			.WithTitle("Reset")
			.WithMenuPlacement("View");

		CommandDescriptor withSupport = original.WithSupport(() => false);

		Assert.IsTrue(original.IsSupported());
		Assert.IsFalse(withSupport.IsSupported());
		Assert.AreEqual("Reset", withSupport.Title);
		Assert.AreEqual("View", withSupport.MenuPlacement?.Container);
		Assert.IsFalse(withSupport.WithTitle("Other").IsSupported(), "A later With... keeps the check.");
		Assert.IsFalse(withSupport.WithSingleRun().IsSupported());
	}
}
