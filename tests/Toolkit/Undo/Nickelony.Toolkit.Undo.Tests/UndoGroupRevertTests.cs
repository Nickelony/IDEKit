namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoGroupRevertTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task RevertAsync_UndoesTheEntriesNewestFirstAndAddsNoStep()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		List<string> log = [];
		int raised = 0;

		history.Changed += (_, _) => raised++;

		UndoGroup group = tracker.BeginGroup("Raise floors", "ada");

		history.Record(new RecordingUndoEntry("first", log));
		history.Record(new RecordingUndoEntry("second", log));

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreEqual("Raise floors", result.Description);
		Assert.IsNull(result.Step, "What an open group holds is no step yet.");
		Assert.IsTrue(group.IsClosed);

		Assert.AreSequenceEqual(
			["check-undo second", "check-undo first", "undo second", "undo first", "dispose second", "dispose first"],
			log
		);

		Assert.IsFalse(history.CanUndo);
		Assert.IsFalse(history.CanRedo);
		Assert.AreEqual(2, raised, "The first record gave the history unsaved changes, and the revert took them away.");
	}

	[TestMethod]
	public async Task RevertAsync_KeepsTheStepsAndTheRedoListThatWereThereBefore()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		history.Record(new RecordingUndoEntry("Kept"));
		history.Record(new RecordingUndoEntry("Undone"));

		_ = await history.UndoAsync(TestContext.CancellationToken);

		UndoGroup group = tracker.BeginGroup("Tried");
		history.Record(new RecordingUndoEntry("tried"));

		Assert.AreEqual(UndoOutcome.Applied, (await group.RevertAsync(TestContext.CancellationToken)).Outcome);

		Assert.AreSequenceEqual(["Kept"], [.. history.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Undone"], [.. history.RedoSteps.Select(step => step.Description)], "A commit would have cleared the redo list.");
	}

	[TestMethod]
	[DataRow("alone")]
	[DataRow("with an entry that is taken back")]
	[DataRow("obsolete as it runs")]
	public async Task RevertAsync_ThatLeavesAChangeInTheDocument_EndsTheRedoUnderIt(string kind)
	{
		UndoTestHost host = new();
		List<string> dropped = [];

		_ = host.Write("bob", "r1/a", "bob");
		_ = host.Write("bob", "r1", "over it");
		_ = host.Write("ada", "r2/a", "of ada");
		_ = await host.Level.ForAuthor("bob").UndoAsync(TestContext.CancellationToken);
		_ = await host.Level.ForAuthor("bob").UndoAsync(TestContext.CancellationToken);
		_ = await host.Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);

		host.Level.StepChanged += (_, change) => dropped.Add($"{change.Kind} {change.Step.Description} {change.DropKind}");

		UndoGroup group = host.Open("Ada works", "ada");

		var lost = new RecordingUndoEntry("lost") { Author = "ada", Places = UndoPlaces.Of("r1/a") };

		if (kind == "obsolete as it runs")
			lost.UndoFailure = new UndoRefusedException(UndoReadiness.Obsolete("The brush is gone."));
		else
			lost.UndoReadiness = UndoReadiness.Obsolete("The brush is gone.");

		host.Set("r1/a", "ada");
		host.Level.Record(lost, group);

		if (kind == "with an entry that is taken back")
			_ = host.Write("ada", "r1/b", "taken back", group);

		UndoResult reverted = await group.RevertAsync(TestContext.CancellationToken);
		Assert.AreNotEqual(UndoOutcome.Applied, reverted.Outcome);

		Assert.AreEqual("of ada", UndoTestHost.Show(host.Level.RedoSteps), "A revert keeps the redo that lies elsewhere.");
		Assert.Contains("Dropped bob RedoEnded", dropped);
		Assert.Contains("Dropped over it RedoEnded", dropped);

		Assert.AreEqual(UndoOutcome.NothingToApply, (await host.Level.ForAuthor("bob").RedoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("ada", host["r1/a"]);
	}

	[TestMethod]
	[DataRow("The asset is gone", "The asset is gone. Some")]
	[DataRow("The asset is gone.", "The asset is gone. Some")]
	[DataRow("Is the asset gone?", "Is the asset gone? Some")]
	public async Task RevertAsync_EndsTheSentenceOfTheHost_BeforeItsOwn(string reason, string expected)
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		UndoGroup group = tracker.BeginGroup("Import");

		history.Record(new RecordingUndoEntry("import") { UndoReadiness = UndoReadiness.Obsolete(reason) });
		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.StartsWith($"import: {expected}", result.Message);
	}

	[TestMethod]
	public async Task RevertAsync_UndoesTheEntriesOfEveryHistoryTheGroupTouched()
	{
		UndoTracker tracker = new();
		UndoHistory first = tracker.CreateHistory("a.lua");
		UndoHistory second = tracker.CreateHistory("b.lua");
		List<string> log = [];

		UndoGroup group = tracker.BeginGroup("Rename");

		first.Record(new RecordingUndoEntry("edit a", log));
		tracker.RecordSpanning(new RecordingUndoEntry("move both", log), [first, second]);
		second.Record(new RecordingUndoEntry("edit b", log));

		Assert.AreEqual(UndoOutcome.Applied, (await group.RevertAsync(TestContext.CancellationToken)).Outcome);

		Assert.AreSequenceEqual(["undo edit b", "undo move both", "undo edit a"], [.. log.Where(line => line.StartsWith("undo ", StringComparison.Ordinal))]);
		Assert.IsFalse(first.CanUndo);
		Assert.IsFalse(second.CanUndo);
	}

	[TestMethod]
	public async Task RevertAsync_OfAGroupThatCollectedNothing_AnswersNothingToApplyAndClosesIt()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		UndoGroup group = tracker.BeginGroup("Nothing");

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.NothingToApply, result.Outcome);
		Assert.IsTrue(group.IsClosed);

		history.Record(new RecordingUndoEntry("Later"));

		Assert.AreSequenceEqual(["Later"], [.. history.UndoSteps.Select(step => step.Description)], "A record after the revert is a step of its own.");
	}

	[TestMethod]
	public async Task RevertAsync_OnANestedHandle_ThrowsAndLeavesTheGroupOpen()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		using UndoGroup outer = tracker.BeginGroup("Outer");
		UndoGroup inner = tracker.BeginGroup("Inner");

		Assert.IsFalse(outer.IsNested);
		Assert.IsTrue(inner.IsNested);

		history.Record(new RecordingUndoEntry("a"));

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await inner.RevertAsync(TestContext.CancellationToken));

		Assert.IsFalse(outer.IsClosed);
	}

	[TestMethod]
	public async Task RevertAsync_OfAClosedGroup_Throws_AndADisposalAfterARevertDoesNothing()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		UndoGroup committed = tracker.BeginGroup("Committed");
		history.Record(new RecordingUndoEntry("a"));
		committed.Dispose();

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await committed.RevertAsync(TestContext.CancellationToken));

		UndoGroup reverted = tracker.BeginGroup("Reverted");
		history.Record(new RecordingUndoEntry("b"));

		_ = await reverted.RevertAsync(TestContext.CancellationToken);
		reverted.Dispose();

		Assert.AreSequenceEqual(["Committed"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task RevertAsync_WhenACheckIsBlocked_RunsNoEntryAndCommitsTheStep()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		List<string> log = [];

		UndoGroup group = tracker.BeginGroup("Step");

		history.Record(new RecordingUndoEntry("first", log));
		history.Record(new RecordingUndoEntry("second", log) { UndoReadiness = UndoReadiness.Blocked("The level is locked.") });

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.Contains("The level is locked.", result.Message ?? string.Empty);
		Assert.IsFalse(log.Any(line => line.StartsWith("undo ", StringComparison.Ordinal)), "No entry ran.");
		Assert.AreSequenceEqual(["Step"], [.. history.UndoSteps.Select(step => step.Description)], "The step stays for the user to undo.");
	}

	[TestMethod]
	public async Task RevertAsync_WhenTheFirstEntryRefusesAsItRuns_CommitsTheStep()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		UndoGroup group = tracker.BeginGroup("Step");

		history.Record(new RecordingUndoEntry("only") { UndoFailure = new UndoRefusedException(UndoReadiness.Blocked("The file is read-only.")) });

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("The file is read-only.", result.Message);
		Assert.AreSequenceEqual(["Step"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task RevertAsync_WithACanceledToken_RunsNoEntryAndCommitsTheStep()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		List<string> log = [];

		UndoGroup group = tracker.BeginGroup("Step");
		history.Record(new RecordingUndoEntry("a", log));

		UndoResult result = await group.RevertAsync(new CancellationToken(canceled: true));

		Assert.AreEqual(UndoOutcome.Canceled, result.Outcome);
		Assert.IsEmpty(log);
		Assert.AreSequenceEqual(["Step"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	[DataRow(false, DisplayName = "the first one that runs")]
	[DataRow(true, DisplayName = "the last one that runs")]
	public async Task RevertAsync_WhenAnEntryThrows_DropsTheEntriesAndSetsABarrier(bool isLast)
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		InvalidOperationException failure = new("The room is gone.");

		history.Record(new RecordingUndoEntry("Before"));

		UndoGroup group = tracker.BeginGroup("Step");

		RecordingUndoEntry first = new("first") { UndoFailure = isLast ? failure : null };
		RecordingUndoEntry second = new("second") { UndoFailure = isLast ? null : failure };

		history.Record(first);
		history.Record(second);

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.AreSame(failure, result.Exception);
		Assert.IsFalse(history.CanUndo, "The barrier ended the history that came before it.");
		Assert.AreEqual("the failed revert of \"Step\"", history.BarrierDescription);
		Assert.AreEqual(1, first.DisposeCount);
		Assert.AreEqual(1, second.DisposeCount);
	}

	[TestMethod]
	public async Task RevertAsync_DropsWhatTheUndoOfAnEntryRecords()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		RecordingUndoEntry playback = new("recorded by the playback");

		UndoGroup group = tracker.BeginGroup("Step");

		history.Record(new RecordingUndoEntry("a") { OnUndo = () => history.Record(playback) });

		Assert.AreEqual(UndoOutcome.Applied, (await group.RevertAsync(TestContext.CancellationToken)).Outcome);

		Assert.IsFalse(history.CanUndo, "What the undo recorded belongs to the entry that ran.");
		Assert.AreEqual(1, playback.DisposeCount);
	}

	[TestMethod]
	public async Task RevertAsync_ClosesTheAmbientGroup_SoALaterGroupIsAStepOfItsOwn()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		UndoGroup group = tracker.BeginGroup("Tried");
		history.Record(new RecordingUndoEntry("a"));

		_ = await group.RevertAsync(TestContext.CancellationToken);

		using (UndoGroup next = tracker.BeginGroup("Next"))
		{
			Assert.IsFalse(next.IsNested);
			history.Record(new RecordingUndoEntry("b"));
		}

		Assert.AreSequenceEqual(["Next"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task RevertAsync_FromInsideAnUndoThatHoldsTheHistory_IsRefusedAndCommitsTheStepOnceTheUndoEnded()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		RecordingUndoEntry outer = new("outer") { Places = UndoPlaces.Of("walls") };
		List<string> log = [];

		history.Record(outer);

		UndoGroup group = tracker.BeginGroup("Inner");
		history.Record(new RecordingUndoEntry("in the group", log) { Places = UndoPlaces.Of("floor") });

		Task<UndoResult>? inner = null;
		outer.OnUndo = () => inner = group.RevertAsync(TestContext.CancellationToken).AsTask();

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync(TestContext.CancellationToken)).Outcome);

		Assert.IsNotNull(inner);
		UndoResult reverted = await inner;

		Assert.AreEqual(UndoOutcome.Refused, reverted.Outcome, "The revert would wait for the lane of the undo that waits for it.");
		Assert.IsEmpty(log, "No entry of the group ran.");
		Assert.AreSequenceEqual(["Inner"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task RevertAsync_AfterAnotherFlowCommittedAStepOnTheHistory_IsRefusedAndKeepsBothSteps()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		UndoGroup group = tracker.BeginGroup("Batch", "ada");
		history.Record(new RecordingUndoEntry("set 5", log));

		await InAnotherFlowAsync(() => history.Record(new RecordingUndoEntry("User edit", log)));

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual(
			"Another change reached the history after \"Batch\" began, so taking it back would undo over that change. "
				+ "Undo 'User edit' first; it came after 'Batch'. Nothing was taken back, and the group commits as its disposal would.",
			result.Message
		);

		Assert.IsFalse(log.Any(line => line.StartsWith("undo ", StringComparison.Ordinal)), "No entry ran over the newer step.");
		Assert.AreSequenceEqual(["User edit", "Batch"], [.. history.UndoSteps.Select(step => step.Description)], "The list has the order of the changes and not that of the commits.");
		Assert.AreEqual("User edit", result.BlockingStep?.Description);
	}

	[TestMethod]
	public async Task RevertAsync_AStepOfAnotherFlowBeforeTheGroupReachedTheHistory_DoesNotBlockIt()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		UndoGroup group = tracker.BeginGroup("Batch");
		await InAnotherFlowAsync(() => history.Record(new RecordingUndoEntry("User edit", log)));
		history.Record(new RecordingUndoEntry("set 5", log));

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreSequenceEqual(["User edit"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task RevertAsync_AfterASaveWhileTheGroupHeldEntries_LeavesTheHistoryDirty()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		UndoGroup group = tracker.BeginGroup("Batch");
		history.Record(new RecordingUndoEntry("set 5"));
		history.MarkSaved();

		Assert.AreEqual(UndoOutcome.Applied, (await group.RevertAsync(TestContext.CancellationToken)).Outcome);
		Assert.IsTrue(history.IsDirty, "The file holds the change that the revert took back.");
	}

	[TestMethod]
	public async Task RevertAsync_AfterASaveBeforeTheGroup_LeavesTheHistoryClean()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		history.MarkSaved();
		UndoGroup group = tracker.BeginGroup("Batch");
		history.Record(new RecordingUndoEntry("set 5"));

		Assert.AreEqual(UndoOutcome.Applied, (await group.RevertAsync(TestContext.CancellationToken)).Outcome);
		Assert.IsFalse(history.IsDirty);
	}

	[TestMethod]
	public async Task RevertAsync_UnderAStepThatCameDuringARunOnAnotherHistory_IsRefusedAndKeepsTheStep()
	{
		UndoTracker tracker = new();
		UndoHistory level = tracker.CreateHistory("level");
		UndoHistory rooms = tracker.CreateHistory("rooms");
		GatedUndoEntry slow = new("slow");
		List<string> log = [];

		rooms.Record(slow);

		UndoGroup group = tracker.BeginGroup("Batch");
		level.Record(new RecordingUndoEntry("set 5", log));

		Task<UndoResult> undo = InAnotherFlowAsync(() => rooms.UndoAsync().AsTask());
		await slow.UndoStarted.WaitAsync(s_timeout);

		await InAnotherFlowAsync(() => tracker.RecordSpanning(new RecordingUndoEntry("Move both", log), [level, rooms]));
		await InAnotherFlowAsync(() => level.Record(new RecordingUndoEntry("User edit", log)));

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.DoesNotContain("undo set 5", log);

		slow.ReleaseUndo();
		Assert.AreEqual(UndoOutcome.Applied, (await undo.WaitAsync(s_timeout)).Outcome);

		Assert.AreSequenceEqual(
			["User edit", "Move both", "Batch"],
			[.. level.UndoSteps.Select(step => step.Description)],
			"The edit of the user did not land on a taken-back state."
		);
	}

	[TestMethod]
	public async Task RevertAsync_AfterABarrierDroppedPartOfTheGroup_TakesBackTheRestAndAnswersIncomplete()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<string> log = [];

		UndoGroup group = tracker.BeginGroup("Batch");

		history.Record(new RecordingUndoEntry("set 5", log));
		history.RecordBarrier("the failed undo of \"Move\"");
		history.Record(new RecordingUndoEntry("set 6", log));

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome, "The document still holds what the dropped entry did.");
		Assert.AreEqual("Batch", result.Description);
		Assert.AreEqual(
			"Part of \"Batch\" could not be taken back, because a history ended at the failed undo of \"Move\", "
				+ "so the document still holds that part. The rest was taken back.",
			result.Message
		);

		Assert.Contains("undo set 6", log);
		Assert.DoesNotContain("undo set 5", log);
		Assert.IsTrue(group.IsClosed);
		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task RevertAsync_AfterAClearDroppedEveryEntryOfTheGroup_AnswersIncompleteAndNotNothingToApply()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		RecordingUndoEntry edit = new("set 5");

		UndoGroup group = tracker.BeginGroup("Batch");

		history.Record(edit);
		tracker.Clear();

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		Assert.AreEqual(
			"\"Batch\" could not be taken back, because a history was cleared, which forgot its changes.",
			result.Message
		);

		Assert.DoesNotContain("undo set 5", edit.Log);
		Assert.AreEqual(1, edit.DisposeCount);
		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task RevertAsync_WhenABarrierDropsOneHistoryWhileItWaits_TakesBackTheOtherAndAnswersIncomplete()
	{
		UndoTracker tracker = new();
		UndoHistory level = tracker.CreateHistory("level");
		UndoHistory rooms = tracker.CreateHistory("rooms");
		GatedUndoEntry slow = new("slow") { Places = UndoPlaces.Of("walls") };
		List<string> log = [];

		level.Record(slow);

		UndoGroup group = tracker.BeginGroup("Batch");
		level.Record(new RecordingUndoEntry("set 5", log) { Places = UndoPlaces.Of("floor") });
		rooms.Record(new RecordingUndoEntry("add room", log));

		Task<UndoResult> undo = InAnotherFlowAsync(() => level.UndoAsync().AsTask());
		await slow.UndoStarted.WaitAsync(s_timeout);

		level.RecordBarrier("permanent delete");
		Task<UndoResult> revert = group.RevertAsync(TestContext.CancellationToken).AsTask();

		slow.ReleaseUndo();
		_ = await undo.WaitAsync(s_timeout);

		UndoResult result = await revert.WaitAsync(s_timeout);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		StringAssert.StartsWith(result.Message, "Part of \"Batch\" could not be taken back, because a history ended at permanent delete");
		Assert.AreSequenceEqual(["undo add room"], [.. log.Where(line => line.StartsWith("undo ", StringComparison.Ordinal))]);
		Assert.IsFalse(rooms.CanUndo);
		Assert.IsFalse(level.CanUndo);
	}

	[TestMethod]
	public async Task RevertAsync_WhenABarrierLandsWhileItWaitsForTheHistory_LeavesNoStep()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		GatedUndoEntry slow = new("slow") { Places = UndoPlaces.Of("walls") };
		RecordingUndoEntry edit = new("set 5") { Places = UndoPlaces.Of("floor") };

		history.Record(slow);

		UndoGroup group = tracker.BeginGroup("Batch");
		history.Record(edit);

		Task<UndoResult> undo = InAnotherFlowAsync(() => history.UndoAsync().AsTask());
		await slow.UndoStarted.WaitAsync(s_timeout);

		history.RecordBarrier("permanent delete");
		Task<UndoResult> revert = group.RevertAsync(TestContext.CancellationToken).AsTask();

		slow.ReleaseUndo();
		_ = await undo.WaitAsync(s_timeout);

		UndoResult result = await revert.WaitAsync(s_timeout);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome, "The document still holds what the dropped entry did.");
		Assert.AreEqual(
			"\"Batch\" could not be taken back, because a history ended at permanent delete, so the document still holds its changes.",
			result.Message
		);

		Assert.IsFalse(history.CanUndo, "The barrier dropped the entry of the group, as it does on the way to a disposal.");
		Assert.AreEqual("permanent delete", history.BarrierDescription);
		Assert.AreEqual(1, edit.DisposeCount);
	}

	[TestMethod]
	public async Task RevertAsync_CanceledAfterABarrierDroppedEverything_LeavesNoStep()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		GatedUndoEntry slow = new("slow") { Places = UndoPlaces.Of("walls") };
		RecordingUndoEntry edit = new("set 5") { Places = UndoPlaces.Of("floor") };

		history.Record(slow);

		UndoGroup group = tracker.BeginGroup("Batch");
		history.Record(edit);

		Task<UndoResult> undo = InAnotherFlowAsync(() => history.UndoAsync().AsTask());
		await slow.UndoStarted.WaitAsync(s_timeout);

		history.RecordBarrier("permanent delete");

		Assert.AreEqual(UndoOutcome.Incomplete, (await group.RevertAsync(new CancellationToken(canceled: true))).Outcome);

		slow.ReleaseUndo();
		_ = await undo.WaitAsync(s_timeout);

		Assert.IsFalse(history.CanUndo, "The barrier dropped the entry of the group, so no step sits above it.");
		Assert.AreEqual(1, edit.DisposeCount);
	}

	[TestMethod]
	public async Task RevertAsync_RefusedByAnEntryAfterABarrierLanded_LeavesNoStep()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		TaskCompletionSource checkStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource checkGate = new(TaskCreationOptions.RunContinuationsAsynchronously);

		UndoGroup group = tracker.BeginGroup("Batch");

		RecordingUndoEntry edit = new("set 5")
		{
			UndoCheck = async () =>
			{
				checkStarted.TrySetResult();
				await checkGate.Task;

				return UndoReadiness.Blocked("The level is locked.");
			},
		};

		history.Record(edit);

		Task<UndoResult> revert = group.RevertAsync(TestContext.CancellationToken).AsTask();
		await checkStarted.Task.WaitAsync(s_timeout);

		// The entries of the group are in use, so they leave when the revert ends.
		history.RecordBarrier("permanent delete");
		checkGate.SetResult();

		UndoResult result = await revert.WaitAsync(s_timeout);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual(
			"set 5: The level is locked. "
				+ "Some or all of \"Batch\" stays in the document with no step to undo, because a history ended at permanent delete.",
			result.Message,
			"The refusal promises no step."
		);

		Assert.IsFalse(history.CanUndo);
		Assert.AreEqual(1, edit.DisposeCount);
	}

	[TestMethod]
	public async Task RevertAsync_RefusedAfterABarrierDroppedPartOfTheGroup_SaysThatPartHasNoStep()
	{
		UndoTracker tracker = new();
		UndoHistory level = tracker.CreateHistory("level");
		UndoHistory rooms = tracker.CreateHistory("rooms");
		List<string> log = [];

		UndoGroup group = tracker.BeginGroup("Batch");
		level.Record(new RecordingUndoEntry("set 5", log));
		rooms.Record(new RecordingUndoEntry("add room", log));

		level.RecordBarrier("the failed undo of \"Move\"");
		await InAnotherFlowAsync(() => rooms.Record(new RecordingUndoEntry("User edit", log)));

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual(
			"Another change reached the history after \"Batch\" began, so taking it back would undo over that change. "
				+ "Undo 'User edit' first; it came after 'Batch'. Nothing was taken back, and the group commits as its disposal would. "
				+ "Some or all of \"Batch\" stays in the document with no step to undo, because a history ended at the failed undo of \"Move\".",
			result.Message
		);

		Assert.IsFalse(log.Any(line => line.StartsWith("undo ", StringComparison.Ordinal)), "No entry ran over the newer step.");
		Assert.IsFalse(level.CanUndo, "The barrier dropped the entry of the level, so no step can undo it.");
	}

	[TestMethod]
	public async Task RevertAsync_AfterTwoBarriersDroppedPartsOfTheGroup_NamesTheFirst()
	{
		UndoTestHost host = new();
		using UndoGroup group = host.Tracker.BeginGroup("Batch");

		_ = host.Write(author: null, "r1/a", "1");
		_ = host.Write(author: null, "r2/a", "2");
		_ = host.InOwnFlow(RecordBoth);

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		Assert.Contains("because a history ended at the first purge,", result.Message!);

		bool RecordBoth()
		{
			host.Level.RecordBarrier("the first purge", UndoPlaces.Of("r1"));
			host.Level.RecordBarrier("the second purge", UndoPlaces.Of("r2"));
			return true;
		}
	}

	// Nothing of the group is on a list after a failure, so the message has no part to set apart.
	[TestMethod]
	public async Task RevertAsync_ThatFailsAfterABarrierDroppedPartOfTheGroup_SaysWhatFailedAndNoMore()
	{
		UndoTestHost host = new();
		using UndoGroup group = host.Tracker.BeginGroup("Batch");

		_ = host.Write(author: null, "r1/a", "1");
		_ = host.Write(author: null, "r2/a", "2", fails: true);

		_ = host.InOwnFlow(() =>
		{
			host.Level.RecordBarrier("a purge", UndoPlaces.Of("r1"));
			return true;
		});

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.AreEqual("The disk is full.", result.Message);
		Assert.IsEmpty(host.Level.UndoSteps);
	}

	[TestMethod]
	public async Task RevertAsync_AfterAClearDuringARunOnAnotherHistory_AnswersIncomplete()
	{
		UndoTracker tracker = new();
		UndoHistory level = tracker.CreateHistory("level");
		UndoHistory rooms = tracker.CreateHistory("rooms");
		GatedUndoEntry slow = new("slow");
		RecordingUndoEntry edit = new("set 5");

		rooms.Record(slow);

		UndoGroup group = tracker.BeginGroup("Batch");
		level.Record(edit);

		Task<UndoResult> undo = InAnotherFlowAsync(() => rooms.UndoAsync().AsTask());
		await slow.UndoStarted.WaitAsync(s_timeout);

		await InAnotherFlowAsync(tracker.Clear);

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome);
		Assert.AreEqual(
			"\"Batch\" could not be taken back, because a history was cleared, which forgot its changes.",
			result.Message
		);

		slow.ReleaseUndo();
		_ = await undo.WaitAsync(s_timeout);

		Assert.IsFalse(level.CanUndo, "The clear dropped the entry of the group before the commit.");
		Assert.DoesNotContain("undo set 5", edit.Log);
		Assert.AreEqual(1, edit.DisposeCount);
	}

	[TestMethod]
	public async Task RevertAsync_AfterABarrierDroppedASpanningEntry_IgnoresAChangeOfTheOtherHistory()
	{
		UndoTracker tracker = new();
		UndoHistory level = tracker.CreateHistory("level");
		UndoHistory rooms = tracker.CreateHistory("rooms");
		UndoHistory lights = tracker.CreateHistory("lights");
		List<string> log = [];

		UndoGroup group = tracker.BeginGroup("Batch");
		tracker.RecordSpanning(new RecordingUndoEntry("Move both", log), [level, rooms]);
		lights.Record(new RecordingUndoEntry("dim", log));

		level.RecordBarrier("the failed undo of \"Move\"");

		// The group holds nothing of the rooms any more, so the edit of the user there is no step that the revert would undo over.
		await InAnotherFlowAsync(() => rooms.Record(new RecordingUndoEntry("User edit", log)));

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome, result.Message);
		Assert.AreSequenceEqual(["undo dim"], [.. log.Where(line => line.StartsWith("undo ", StringComparison.Ordinal))]);
		Assert.IsFalse(lights.CanUndo);
		Assert.AreSequenceEqual(["User edit"], [.. rooms.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task RevertAsync_AfterABarrierDroppedASpanningEntry_KeepsTheSavedPointOfTheOtherHistory()
	{
		UndoTracker tracker = new();
		UndoHistory level = tracker.CreateHistory("level");
		UndoHistory rooms = tracker.CreateHistory("rooms");
		UndoHistory lights = tracker.CreateHistory("lights");
		List<string> log = [];

		UndoGroup group = tracker.BeginGroup("Batch");
		tracker.RecordSpanning(new RecordingUndoEntry("Move both", log), [level, rooms]);
		lights.Record(new RecordingUndoEntry("dim", log));

		rooms.MarkSaved();
		level.RecordBarrier("the failed undo of \"Move\"");

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome, result.Message);
		Assert.AreSequenceEqual(["undo dim"], [.. log.Where(line => line.StartsWith("undo ", StringComparison.Ordinal))]);
		Assert.IsFalse(rooms.IsDirty, "No step can undo the dropped entry that the file holds, so the rooms stay at the saved state.");
	}

	[TestMethod]
	public async Task RevertAsync_WithASaveInBetween_LosesTheSavedPoint()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		GatedUndoEntry edit = new("set 5");

		UndoGroup group = tracker.BeginGroup("Batch");
		history.Record(edit);
		history.MarkSaved();

		Task<UndoResult> revert = group.RevertAsync(TestContext.CancellationToken).AsTask();
		await edit.UndoStarted.WaitAsync(s_timeout);

		// The file can hold the group, or a half of it, and nothing tells.
		history.MarkSaved();
		edit.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await revert.WaitAsync(s_timeout)).Outcome);
		Assert.IsTrue(history.IsDirty);
	}

	[TestMethod]
	public async Task RevertAsync_CanceledWhileItWaitsForAnotherRun_RunsNoEntry()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		GatedUndoEntry slow = new("slow") { Places = UndoPlaces.Of("walls") };
		RecordingUndoEntry edit = new("set 5") { Places = UndoPlaces.Of("floor") };
		using CancellationTokenSource source = new();

		history.Record(slow);

		UndoGroup group = tracker.BeginGroup("Batch");
		history.Record(edit);

		Task<UndoResult> undo = InAnotherFlowAsync(() => history.UndoAsync().AsTask());
		await slow.UndoStarted.WaitAsync(s_timeout);

		Task<UndoResult> revert = group.RevertAsync(source.Token).AsTask();
		await source.CancelAsync();

		Assert.AreEqual(UndoOutcome.Canceled, (await revert.WaitAsync(s_timeout)).Outcome, "The answer does not wait for the other run.");
		Assert.DoesNotContain("undo set 5", edit.Log);

		slow.ReleaseUndo();
		_ = await undo.WaitAsync(s_timeout);

		Assert.AreEqual("Batch", UndoTestHost.Show(history.UndoSteps), "The group commits as its disposal would.");
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task RevertAsync_OverAHistoryWithoutSteps_TakesBackEverything(bool hasOtherHistory)
	{
		UndoTracker tracker = new();
		UndoHistory off = tracker.CreateHistory("off", new UndoHistoryOptions { MaxDepth = 0 });
		UndoHistory on = tracker.CreateHistory("on");
		RecordingUndoEntry edit = new("set 5");

		UndoGroup group = tracker.BeginGroup("Batch");
		off.Record(edit);

		if (hasOtherHistory)
			on.Record(new RecordingUndoEntry("add room"));

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.Contains("undo set 5", edit.Log);
		Assert.AreEqual(1, edit.DisposeCount);
		Assert.IsFalse(off.IsDirty);
		Assert.IsFalse(on.CanUndo);
	}

	// Everything that an action can do at r1/b so that no entry of its group takes it back. Only the last two leave nothing.
	private static readonly Dictionary<string, Action<UndoTestHost, UndoGroup>> s_changes = new()
	{
		["a capture whose state cannot be read"] = (host, _) => Fail(host, group: null),
		["the same with the group by name"] = (host, group) => host.InOwnFlow(() =>
		{
			Fail(host, group);
			return true;
		}),
		["the same in a nested group"] = (host, _) =>
		{
			using (host.Tracker.BeginGroup("nested"))
				Fail(host, group: null);
		},
		["a barrier"] = (host, _) =>
		{
			host.Set("r1/b", "2");
			host.Level.RecordBarrier("a permanent delete", UndoPlaces.Of("r1/b"));
		},
		["a barrier in another history"] = (host, _) =>
		{
			host.Set("r1/b", "2");
			host.Tree.RecordBarrier("a permanent delete");
		},
		["a change that is cleared"] = (host, group) =>
		{
			_ = host.Write(author: null, "r1/b", "2", group, host.Tree);
			host.Tree.Clear();
		},
		["a change of a history that is removed"] = (host, group) =>
		{
			_ = host.Write(author: null, "r1/b", "2", group, host.Tree);
			host.Tracker.RemoveHistory(host.Tree.Key);
		},
		["a change under a step that is discarded"] = (host, _) =>
		{
			WriteBothOver(host);
			host.Level.Discard(host.Level.UndoSteps[0], "a reload");
		},
		["a change under a step beyond a limit"] = (host, group) =>
		{
			WriteBothOver(host);

			for (int count = 0; count < UndoHistoryOptions.Default.MaxDepth; count++)
				_ = host.InOwnFlow(() => host.Write("linus", "r2/a", "4"));
		},
		["a change that the undo of another flow writes over"] = (host, group) => host.InOwnFlow(() =>
		{
			_ = host.Write("linus", "r1/b", "0");

			using (host.Tracker.BeginGroup("work", "linus"))
			{
				_ = host.Write("linus", "r1/b", "1");
				_ = host.Write("linus", "r2/a", "1", onUndo: () => host.InOwnFlow(() => host.Write(author: null, "r1/b", "2", group)));
			}

			return host.Level.ForAuthor("linus").UndoAsync().AsTask();
		}),
		["a capture that ended unchanged"] = (host, _) => host.Capture("drag", author: null, "r1/b").EndUnchanged(),
		["a barrier of another flow elsewhere"] = (host, _) => host.InOwnFlow(() =>
		{
			host.Tree.RecordBarrier("a permanent delete");
			return true;
		}),
	};

	public static IEnumerable<object[]> Changes => s_changes.Keys.SelectMany(name => new object[][] { [name, false], [name, true] });

	[TestMethod]
	[DynamicData(nameof(Changes))]
	public async Task RevertAsync_SaysThatTheActionIsGone_OnlyWhenTheDocumentHoldsNothingOfIt(string change, bool hasOtherEntry)
	{
		UndoTestHost host = new();
		using UndoGroup group = host.Tracker.BeginGroup("Batch");

		if (hasOtherEntry)
			_ = host.Write(author: null, "r1/a", "1");

		s_changes[change](host, group);

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual("-", host["r1/a"], "The revert takes back what it can.");

		if (host["r1/b"] == "-")
		{
			Assert.AreEqual(hasOtherEntry ? UndoOutcome.Applied : UndoOutcome.NothingToApply, result.Outcome, result.Message);
			return;
		}

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome, result.Message);

		string becauseOf = change switch
		{
			"a change that the undo of another flow writes over" => "which wrote over",
			"a change that is cleared" or "a change of a history that is removed" => "because a history was cleared, which forgot",
			_ => "so the document still holds",
		};

		Assert.Contains(becauseOf, result.Message!);
	}

	[TestMethod]
	[DataRow("Files", true, " in 'Files'")]
	[DataRow("Files", false, " in 'Files'")]
	[DataRow(null, true, " in one of its histories")]
	[DataRow(null, false, "")]
	public async Task RevertAsync_ThatIsRefused_NamesTheStepItsAuthorAndItsHistory(string? displayName, bool hasOtherHistory, string there)
	{
		UndoTestHost host = new();
		using UndoGroup group = host.Tracker.BeginGroup("Batch", "ada");

		host.Tree.DisplayName = displayName;

		if (hasOtherHistory)
			_ = host.Write("ada", "r1/a", "1");

		host.Tree.Record(new RecordingUndoEntry("Rename") { Places = UndoPlaces.Of("r1/a") });
		_ = host.InOwnFlow(() => host.Write("grace", "r1/a", "Type", history: host.Tree));

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.Contains($"Undo 'Type' by 'grace'{there} first; it came after 'Batch'.", result.Message!);
		Assert.AreSame(host.Tree, result.BlockingStep?.History);
	}

	// Between its two entries, the undo of 'S' lets the group change something. Its second entry then writes over r1/a.
	[TestMethod]
	[DataRow("all of it is gone", true)]
	[DataRow("a step over it goes with what the undo changes", false)]
	[DataRow("the same entry changes another place too", false)]
	[DataRow("a barrier ends another part later", false)]
	[DataRow("a barrier ended another part before", false)]
	public async Task RevertAsync_SaysThatARunWroteOverTheGroup_OnlyWhenTheDocumentHoldsNothingOfIt(string change, bool isGone)
	{
		UndoTestHost host = new();
		UndoGroup group = host.Open("G", "ada");

		void Change()
		{
			if (change.StartsWith("a step over it", StringComparison.Ordinal))
			{
				_ = host.Write("ada", "r1/b", "held", group);
				_ = host.InOwnFlow(() => host.Write("grace", "r1", "both"));
				return;
			}

			if (change.EndsWith("before", StringComparison.Ordinal))
				EndTree();

			_ = host.Write("ada", change.StartsWith("the same entry", StringComparison.Ordinal) ? "r1" : "r1/a", "held", group);

			if (change.EndsWith("later", StringComparison.Ordinal))
				_ = host.Write("ada", "r2/a", "held", group, host.Tree);
		}

		void ChangeInOwnFlow()
		{
			_ = host.InOwnFlow(() =>
			{
				Change();
				return true;
			});
		}

		void EndTree()
		{
			if (!change.EndsWith("later", StringComparison.Ordinal))
				_ = host.Write("ada", "r2/a", "held", group, host.Tree);

			_ = host.InOwnFlow(() =>
			{
				host.Tree.RecordBarrier("a permanent delete");
				return true;
			});
		}

		using (host.Tracker.BeginGroup("S", "linus"))
		{
			_ = host.Write("linus", "r1/a", "first");
			host.Level.Record(new RecordingUndoEntry("second") { Places = UndoPlaces.Of("elsewhere"), OnUndo = ChangeInOwnFlow });
		}

		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.ForAuthor("linus").UndoAsync(TestContext.CancellationToken)).Outcome);

		if (change.EndsWith("later", StringComparison.Ordinal))
			EndTree();

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Incomplete, result.Outcome, result.Message);
		Assert.AreEqual(!isGone, host.Values.Contains("held", StringComparison.Ordinal) || host["r1/b"] == "both", host.Values);
		Assert.Contains(isGone ? "which wrote over its changes" : "so the document still holds its changes", result.Message!);
	}

	[TestMethod]
	public async Task RevertAsync_RefusedAfterARunWroteOverPartOfTheGroup_SaysWhatBecameOfThatPart()
	{
		UndoTestHost host = new();
		UndoGroup group = host.Open("G", "ada");

		using (host.Tracker.BeginGroup("S", "linus"))
		{
			_ = host.Write("linus", "r1/a", "first");
			_ = host.Write("linus", "r1/b", "second", onUndo: () => _ = host.InOwnFlow(() => host.Write("ada", "r1/a", "held", group)));
		}

		_ = await host.Level.ForAuthor("linus").UndoAsync(TestContext.CancellationToken);

		_ = host.Write("ada", "r2/a", "kept", group);
		_ = host.InOwnFlow(() => host.Write("grace", "r2/a", "over"));

		UndoResult result = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.EndsWith(
			"Some or all of \"G\" was written over with no step to undo, because the undo of \"S\" changed the same place in the meantime.",
			result.Message!
		);
		Assert.AreEqual("- - over", host.Values);
	}

	[TestMethod]
	public async Task ARevertOfAGroupThatAnEntryOpenedInItsUndo_IsRefused_BecauseWhatItRecordedBelongsToTheEntry()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		UndoResult? revert = null;

		async ValueTask OpenAndRevertAsync(CancellationToken cancellationToken)
		{
			UndoGroup group = tracker.BeginGroup("group");
			history.Record(new RecordingUndoEntry("inside"));
			revert = await group.RevertAsync(cancellationToken);
		}

		history.Record(UndoEntryFactory.Create("move", OpenAndRevertAsync, _ => ValueTask.CompletedTask));

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual(UndoOutcome.Refused, revert?.Outcome);
	}

	[TestMethod]
	public async Task ADisposalWhileTheRevertRuns_CommitsNothing()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		GatedUndoEntry gated = new("move");

		UndoGroup group = tracker.BeginGroup("group");
		history.Record(gated);

		Task<UndoResult> revert = group.RevertAsync(TestContext.CancellationToken).AsTask();
		await gated.UndoStarted.WaitAsync(s_timeout, TestContext.CancellationToken);

		group.Dispose();
		Assert.IsEmpty(history.UndoSteps);

		gated.ReleaseUndo();
		Assert.AreEqual(UndoOutcome.Applied, (await revert.WaitAsync(s_timeout, TestContext.CancellationToken)).Outcome);
		Assert.IsFalse(history.CanUndo || history.CanRedo);
	}

	/// <summary>Changes <c>r1/b</c> in the group of the flow, and then in another flow over it.</summary>
	private static void WriteBothOver(UndoTestHost host)
	{
		_ = host.Write(author: null, "r1/b", "2");
		_ = host.InOwnFlow(() => host.Write("linus", "r1/b", "3"));
	}

	/// <summary>Changes <c>r1/b</c> in a capture whose state cannot be read at the end.</summary>
	private static void Fail(UndoTestHost host, UndoGroup? group)
	{
		bool canRead = true;
		UndoCaptureRequest<string[]> request = host.CreateRequest("drag", author: null, "r1/b");

		using (
			host.Level.BeginCapture(
				request with
				{
					Group = group,
					CaptureState = () => canRead ? request.CaptureState() : throw new IOException("The level cannot be read."),
				}
			)
		)
		{
			host.Set("r1/b", "2");
			canRead = false;
		}
	}

	// The flow of the group is not copied, so the work does not see the ambient group, as an edit of the user does not.
	private static Task InAnotherFlowAsync(Action action)
	{
		using (ExecutionContext.SuppressFlow())
			return Task.Run(action);
	}

	private static Task<TResult> InAnotherFlowAsync<TResult>(Func<Task<TResult>> work)
	{
		using (ExecutionContext.SuppressFlow())
			return Task.Run(work);
	}
}
