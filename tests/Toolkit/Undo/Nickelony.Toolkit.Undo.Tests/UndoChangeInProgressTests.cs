namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers the places that an open group, an open capture and a run hold while other authors work beside them.
/// </summary>
[TestClass]
public sealed class UndoChangeInProgressTests
{
	private readonly UndoTestHost _host = new();

	public required TestContext TestContext { get; set; }

	private UndoHistory Level => _host.Level;

	/// <summary>Asks for a place from a flow of its own, as another author does.</summary>
	private (UndoGroup? Group, UndoStep? Holder) Take(string author, string place) => _host.InOwnFlow(() =>
	{
		_ = Level.TryBeginGroup("work", UndoPlaces.Of(place), out UndoGroup? group, out UndoStep? holder, author);
		return (group, holder);
	});

	[TestMethod]
	public async Task AnUndo_IsRefusedWhileAnOpenGroupChangedThePlace_AlsoForTheAuthorOfTheGroup()
	{
		UndoGroup group = _host.Open("batch", "linus");

		_ = _host.Write("linus", "r1/a", "1");
		_ = _host.Write("linus", "r1/a", "2", group);

		UndoResult refused = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("batch", refused.BlockingStep?.Description);
		Assert.IsTrue(refused.BlockingStep?.IsInProgress);
		Assert.Contains("still going on", refused.Message ?? string.Empty);
		Assert.AreEqual("2 - -", _host.Values);

		group.Dispose();
		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("1 - -", _host.Values);
	}

	[TestMethod]
	public async Task ARedo_IsRefusedWhileAnOpenGroupChangedThePlace()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = await Level.UndoAsync(TestContext.CancellationToken);

		UndoGroup group = _host.Open("batch", "grace");
		_ = _host.Write("grace", "r1/a", "2", group);

		UndoResult refused = await Level.ForAuthor("ada").RedoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("2 - -", _host.Values);

		_ = await group.RevertAsync(TestContext.CancellationToken);
		UndoResult redone = await Level.ForAuthor("ada").RedoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, "The group took its change back, so the redo of ada came back too.");
		Assert.AreEqual("1 - -", _host.Values);
	}

	[TestMethod]
	public async Task AStepThatLeavesOverAnOpenGroup_TakesTheChangeOfTheGroupAlong()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 1 });
		UndoGroup group = host.Open("batch", "linus");

		_ = host.Write("linus", "r1/a", "1", group);
		_ = host.Write("grace", "r1/a", "2");
		_ = host.Write("grace", "r1/b", "3");
		group.Dispose();

		Assert.AreEqual("3", UndoTestHost.Show(host.Level.UndoSteps), "The change of the group is under a step that stays for good.");

		_ = await host.Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("2 - -", host.Values);
	}

	[TestMethod]
	public void AChangeOfAnOpenGroup_MakesTheHistoryDirtyAtOnce()
	{
		Level.MarkSaved();

		int changedCount = 0;
		Level.Changed += (_, _) => changedCount++;

		using UndoGroup group = _host.Open("batch", "linus");

		Assert.IsFalse(Level.IsDirty);

		_ = _host.Write("linus", "r1/a", "1", group);

		Assert.IsTrue(Level.IsDirty);
		Assert.AreEqual(1, changedCount);
	}

	[TestMethod]
	public void AClear_WhileAGroupIsOpen_KeepsTheHistoryDirty()
	{
		Level.MarkSaved();

		UndoGroup group = _host.Open("batch", "linus");
		_ = _host.Write("linus", "r1/a", "1", group);

		Level.Clear();
		group.Dispose();

		Assert.IsEmpty(Level.UndoSteps);
		Assert.IsTrue(Level.IsDirty, "The level still holds the change that nobody can undo.");
	}

	[TestMethod]
	public async Task ABarrierOnOnePlace_TakesWhatTheOpenGroupChangedThereAndWhatLiesUnderIt()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("grace", "r2/a", "2");

		UndoGroup group = _host.Open("batch", "linus");
		_ = _host.Write("linus", "r1", "3", group);

		Level.RecordBarrier("a purge of b", UndoPlaces.Of("r1/b"));

		Assert.AreEqual("2", UndoTestHost.Show(Level.UndoSteps), "Nobody can undo the step of ada under a change that stays.");
		Assert.AreEqual(UndoOutcome.Incomplete, (await group.RevertAsync(TestContext.CancellationToken)).Outcome);
	}

	[TestMethod]
	public void ABarrierOfTheGroupOnOnePlace_TakesItsOlderChangesThatLieUnderTheLostOne()
	{
		UndoGroup group = _host.Open("batch", "linus");
		_ = _host.Write("linus", "r1/a", "1", group);
		_ = _host.Write("linus", "r1", "2", group);
		_ = _host.Write("linus", "r2/a", "3", group);

		_ = _host.InFlowOf(group, () =>
		{
			Level.RecordBarrier("a purge of b", UndoPlaces.Of("r1/b"));
			return true;
		});

		group.Dispose();

		Assert.AreEqual("r2/a", Level.UndoSteps.Single().Places.ToString());
	}

	[TestMethod]
	public async Task ACapture_HoldsItsPlacesFromItsBeginToItsCommit()
	{
		_ = _host.Write("ada", "r1/a", "1");

		using UndoCaptureHandle<string[]> drag = _host.Capture("drag", "linus", "r1");

		UndoResult refused = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("drag", refused.BlockingStep?.Description);

		_host.Set("r1/a", "2");
		_ = drag.Commit();
		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("1 - -", _host.Values);
	}

	[TestMethod]
	public async Task ARecordInsideACaptureOfItsPlace_IsUndoneWithIt_AndCannotBeDoneAgain()
	{
		using UndoCaptureHandle<string[]> drag = _host.Capture("drag", "linus", "r1");

		_host.Set("r1/a", "1");
		_ = _host.Write("ada", "r1/a", "2");
		_host.Set("r1/a", "3");
		_ = drag.Commit();

		Assert.AreSequenceEqual(["linus", "ada"], Level.UndoSteps.Single().Authors);

		UndoResult undone = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual("- - -", _host.Values, "The undo ends where the capture began.");
		Assert.IsEmpty(Level.RedoSteps, "Neither of the two knows the state between them.");
	}

	[TestMethod]
	public void ABarrierInsideACapture_LeavesNoStepForIt()
	{
		using UndoCaptureHandle<string[]> drag = _host.Capture("drag", "linus", "r1/a");

		Level.RecordBarrier("a purge of a", UndoPlaces.Of("r1/a"));
		_host.Set("r1/a", "1");
		_ = drag.Commit();

		Assert.IsEmpty(Level.UndoSteps, "The old state of the capture is older than the barrier.");
		Assert.IsTrue(Level.IsDirty);
	}

	[TestMethod]
	public void ACaptureOverAStepThatTheHistoryForgot_LeavesNoStep()
	{
		using UndoCaptureHandle<string[]> drag = _host.Capture("drag", "linus", "r1/a");

		_ = _host.Write("ada", "r1/a", "1");
		Level.ClearOwnEntries();
		_host.Set("r1/a", "2");
		_ = drag.Commit();

		Assert.IsEmpty(Level.UndoSteps, "The old state of the capture does not hold the change of ada, which stays for good.");
		Assert.IsTrue(Level.IsDirty);
	}

	// The capture leaves no step, so it ends what a barrier at its places ends, and no more.
	[TestMethod]
	[DataRow("r2/a", "0")]
	[DataRow("r1/b", "")]
	public async Task ACaptureThatABarrierCovered_EndsTheRedoAtItsPlacesOnly(string place, string redo)
	{
		List<UndoDropKind?> dropped = [];

		_ = _host.Write("ada", place, "0");
		_ = await Level.UndoAsync(TestContext.CancellationToken);
		using UndoCaptureHandle<string[]> drag = _host.Capture("drag", "ada", "r1");

		Level.RecordBarrier("a purge of a", UndoPlaces.Of("r1/a"));
		Level.StepChanged += (_, change) => dropped.Add(change.DropKind);
		_host.Set("r1/a", "1");

		Assert.AreEqual(UndoCaptureOutcome.NoStep, drag.Commit());
		Assert.AreEqual(redo, UndoTestHost.Show(Level.RedoSteps));
		Assert.AreSequenceEqual(redo.Length > 0 ? [] : [UndoDropKind.Barrier], dropped);
	}

	[TestMethod]
	public void ACaptureThatABarrierCovered_EndsTheMergesOfTheHistoryAsABarrierDoes()
	{
		using UndoCaptureHandle<string[]> drag = _host.Capture("drag", "ada", "r1/a");

		Level.RecordBarrier("a purge of a", UndoPlaces.Of("r1/a"));
		_ = _host.Write("grace", "r2/a", "1", key: "typing");
		_ = drag.Commit();
		_ = _host.Write("grace", "r2/a", "2", key: "typing");

		Assert.AreEqual("2 | 1", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public void ACaptureThatNamesAGroupThatEnded_IsJudgedByTheGroupOfItsFlow()
	{
		UndoGroup ended = _host.Tracker.BeginGroup("ended");
		ended.Dispose();

		using UndoGroup group = _host.Tracker.BeginGroup("batch", "ada");
		_ = _host.Write("ada", "r1/a", "1");

		UndoCaptureRequest<int> request = new()
		{
			Description = "drag",
			CaptureState = static () => 0,
			ApplyState = static _ => { },
			Places = UndoPlaces.Of("r1/a"),
			Group = ended,
		};

		Assert.IsTrue(Level.TryBeginCapture(request, out UndoCaptureHandle<int>? drag, out UndoStep? holder), holder?.Description);
		drag.EndUnchanged();
	}

	// The change of the group stays under the undone step, as the dropped step does, so the redo still finds the state it was made on.
	[TestMethod]
	[DataRow("discard")]
	[DataRow("barrier")]
	[DataRow("limit")]
	public async Task AChangeOfAGroup_ThatLeavesWithTheStepOverIt_KeepsTheRedoAboveIt(string cause)
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = cause == "limit" ? 1 : 10 });
		using UndoGroup group = host.Open("batch", "grace");

		_ = host.Write("grace", "r1/a", "1", group);
		_ = host.Write("ada", "r1", "2");
		_ = host.Write("linus", "r1/a", "3");

		// Only the flow of the group is free to undo at its places.
		UndoResult undo = await host.InFlowOf(group, () => host.Level.UndoAsync(TestContext.CancellationToken));
		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);

		if (cause == "discard")
			host.Level.Discard(host.Level.UndoSteps[0], "a discard");
		else if (cause == "barrier")
			host.Level.RecordBarrier("a barrier", UndoPlaces.Of("r1/b"));
		else
			_ = host.Write("ada", "r2/a", "4");

		Assert.IsEmpty(group.Content.Changes, "The change left with the step that was made over it.");
		Assert.AreEqual("3", UndoTestHost.Show(host.Level.RedoSteps));

		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.ForAuthor("linus").RedoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreEqual("3", host["r1/a"]);
	}

	[TestMethod]
	public async Task ACaptureOfAGroup_ThatABarrierCovered_MakesTheRevertIncomplete()
	{
		using UndoGroup group = _host.Tracker.BeginGroup("batch", "ada");
		using UndoCaptureHandle<string[]> drag = _host.Capture("drag", "ada", "r1/a");

		Level.RecordBarrier("a purge of a", UndoPlaces.Of("r1/a"));
		_host.Set("r1/a", "1");
		_ = drag.Commit();

		UndoResult reverted = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Incomplete, reverted.Outcome, "The level keeps what the capture did.");
	}

	[TestMethod]
	public async Task ACaptureThatBeganAfterAStep_KeepsItsOwnStepWhenThatOneLeaves()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 1 });
		_ = host.Write("ada", "r1/a", "1");

		using UndoCaptureHandle<string[]> drag = host.Capture("drag", "grace", "r1/a");

		_ = host.Write("ada", "r2/a", "2");
		host.Set("r1/a", "3");
		_ = drag.Commit();

		Assert.AreEqual("drag | 2", UndoTestHost.Show(host.Level.UndoSteps));

		_ = await host.Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("1 - 2", host.Values, "The old state of the capture holds the step that left.");
	}

	[TestMethod]
	public async Task ABarrierUnderACaptureThatJoins_StillNamesItselfWhereTheListEnds()
	{
		Level.RecordBarrier("permanent delete");

		using UndoCaptureHandle<string[]> drag = _host.Capture("drag", "linus", "r1/a");
		_ = _host.Write("ada", "r1/a", "1");
		_host.Set("r1/a", "2");
		_ = drag.Commit();

		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("permanent delete", Level.BarrierDescription);
	}

	[TestMethod]
	public async Task ARun_HoldsThePlacesOfItsStep()
	{
		GatedUndoEntry gated = new("walls") { Places = UndoPlaces.Of("r1/a") };
		Level.Record(gated);

		ValueTask<UndoResult> running = Level.UndoAsync(TestContext.CancellationToken);
		await gated.UndoStarted;

		Assert.AreEqual("walls", Take("ada", "r1").Holder?.Description);
		Assert.IsNotNull(Take("ada", "r1/b").Group);

		gated.ReleaseUndo();
		Assert.AreEqual(UndoOutcome.Applied, (await running).Outcome);
	}

	// Taking places at the start.
	[TestMethod]
	public async Task TryBeginGroup_TakesThePlacesBeforeAnyChange_AndNamesTheHolderToTheNext()
	{
		_ = _host.Write("grace", "r1/a", "0");

		(UndoGroup? first, _) = Take("ada", "r1");
		(UndoGroup? second, UndoStep? holder) = Take("linus", "r1/a");

		Assert.IsNotNull(first);
		Assert.IsNull(second);
		Assert.AreSequenceEqual(["ada"], holder?.Authors ?? []);
		Assert.AreEqual("r1", holder?.Places.ToString());
		Assert.IsNotNull(Take("linus", "r2").Group);

		Assert.AreEqual(UndoOutcome.Refused, (await Level.UndoAsync(TestContext.CancellationToken)).Outcome);

		first.Dispose();

		Assert.IsNotNull(Take("linus", "r1/a").Group);
		Assert.AreEqual("0", UndoTestHost.Show(Level.UndoSteps), "A group that changed nothing leaves no step.");
	}

	[TestMethod]
	public void TryBeginCapture_BeginsOnlyWhereNoOtherChangeIsInProgress()
	{
		Assert.IsTrue(Level.TryBeginCapture(_host.CreateRequest("drag", "ada", "r1/a"), out UndoCaptureHandle<string[]>? first, out UndoStep? none));
		Assert.IsNull(none);

		Assert.IsFalse(Level.TryBeginCapture(_host.CreateRequest("drag", "grace", "r1"), out UndoCaptureHandle<string[]>? second, out UndoStep? holder));
		Assert.IsNull(second);
		Assert.AreSequenceEqual(["ada"], holder.Authors);

		first.Dispose();

		Assert.IsTrue(Level.TryBeginCapture(_host.CreateRequest("drag", "grace", "r1"), out second, out _));
		second.Dispose();
	}

	[TestMethod]
	public async Task AChangeThatLetsGoOfItsPlacesWithoutAStep_RaisesChanged()
	{
		int changedCount = 0;
		Level.Changed += (_, _) => changedCount++;

		Take("ada", "r1").Group?.Dispose();
		Assert.AreEqual(1, changedCount, "Whoever waits for the place can ask again.");

		if (Take("ada", "r1").Group is { } reverted)
			_ = await reverted.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(2, changedCount);

		Level.BeginCapture(_host.CreateRequest("drag", "ada", "r1/a")).Dispose();
		Assert.AreEqual(3, changedCount);

		_host.Open("batch", "ada").Dispose();
		Assert.AreEqual(3, changedCount, "A group that held no place freed none.");
	}

	[TestMethod]
	public async Task ACallFromInsideTheGroup_IsFreeToUndo_UnlessTheGroupChangedThePlaceSince()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("ada", "r1/b", "2");

		using UndoGroup group = _host.Tracker.BeginGroup("batch", "ada");
		_ = _host.Write("ada", "r1/a", "3");

		UndoResult undone = await Level.UndoAsync(TestContext.CancellationToken);
		UndoResult refused = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("2", undone.Description);
		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("3 - -", _host.Values);
	}

	// Taking a group back.
	[TestMethod]
	public async Task ARevert_IsRefusedByAnotherOpenGroupOverThePlace()
	{
		UndoGroup first = _host.Open("first", "ada");
		UndoGroup second = _host.Open("second", "grace");

		_ = _host.Write("ada", "r2/a", "1", first);
		_ = _host.Write("grace", "r2/a", "2", second);

		UndoResult refused = await first.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("- - 2", _host.Values);
		Assert.AreEqual("first", UndoTestHost.Show(Level.UndoSteps), "A refused revert keeps the step of the group.");
	}

	[TestMethod]
	public async Task ARevert_GoesPastTheRecordsOfOthersInOtherPlaces()
	{
		UndoGroup group = _host.Open("batch", "ada");

		_ = _host.Write("ada", "r1/a", "1", group);
		_ = _host.Write("grace", "r2/a", "2");

		UndoResult reverted = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, reverted.Outcome, reverted.Message);
		Assert.AreEqual("- - 2", _host.Values);
	}

	[TestMethod]
	public async Task ARevert_EndsTheUndoneStepsThatWereMadeOverTheGroup()
	{
		UndoGroup group = _host.Tracker.BeginGroup("batch", "grace");

		_ = _host.Write("grace", "r1/a", "1");
		_ = _host.InOwnFlow(() => _host.Write("ada", "r1/a", "2"));
		UndoResult undone = await Level.UndoAsync(TestContext.CancellationToken);
		UndoResult reverted = await group.RevertAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual(UndoOutcome.Applied, reverted.Outcome, reverted.Message);
		Assert.IsEmpty(Level.RedoSteps, "The step of ada was made for what the group had changed.");
		Assert.AreEqual("- - -", _host.Values);
	}
}
