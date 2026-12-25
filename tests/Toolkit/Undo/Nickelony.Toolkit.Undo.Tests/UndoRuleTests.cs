namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers the six rules of the lists with short sessions of several authors, each of which leaves a wrong level or a lost
/// step without its rule.
/// </summary>
[TestClass]
public sealed class UndoRuleTests
{
	private readonly UndoTestHost _host = new();

	public required TestContext TestContext { get; set; }

	private UndoHistory Level => _host.Level;

	// Rule 1: an undo needs nothing in its way.
	[TestMethod]
	public async Task AnUndoOfAnAuthor_GoesPastTheStepsOfOthersInOtherPlaces()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("grace", "r1/b", "2");

		UndoResult undone = await Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual("- 2 -", _host.Values);
		Assert.AreEqual("2", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public async Task AnUndoOfAnAuthor_IsRefusedByALaterStepOfTheSamePlace_AndNamesIt()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("grace", "r1", "2");

		UndoResult refused = await Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreSame(Level.NextUndo, refused.BlockingStep);
		Assert.Contains("'2' by 'grace'", refused.Message ?? string.Empty);
		Assert.AreEqual("2 2 -", _host.Values);
	}

	// The group went on elsewhere, so its last change is newer than the step that lies over its first one.
	[TestMethod]
	public async Task AnUndoOfAGroup_IsRefusedByAStepThatCameBetweenItsChanges()
	{
		UndoGroup group = _host.Open("batch", "linus");

		_ = _host.Write("linus", "r1/a", "1", group);
		_ = _host.Write("ada", "r1/a", "2");
		_ = _host.Write("linus", "r2/a", "3", group);
		group.Dispose();

		UndoResult refused = await Level.ForAuthor("linus").UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("2", refused.BlockingStep?.Description);
		Assert.AreEqual("2 - 3", _host.Values);
	}

	[TestMethod]
	public async Task TheUndoOfAll_TakesTheStepWithTheLastChangeAndNotTheOneThatClosedLast()
	{
		UndoGroup group = _host.Open("group of linus", "linus");

		_ = _host.Write("linus", "r1/b", "1", group);
		_ = _host.Write("ada", "r1/b", "2");
		group.Dispose();

		UndoResult undone = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("2", undone.Description);
		Assert.AreEqual("- 1 -", _host.Values);

		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("- - -", _host.Values);
	}

	// Rule 2: a redo needs the state it was made for.
	[TestMethod]
	public async Task ARedo_IsRefusedUntilTheUndoneStepUnderItIsDoneAgain()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("grace", "r1/a", "2");
		_ = await Level.UndoAsync(TestContext.CancellationToken);
		_ = await Level.UndoAsync(TestContext.CancellationToken);

		UndoResult refused = await Level.ForAuthor("grace").RedoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("1", refused.BlockingStep?.Description);
		Assert.AreEqual("- - -", _host.Values);

		_ = await Level.ForAuthor("ada").RedoAsync(TestContext.CancellationToken);
		UndoResult redone = await Level.ForAuthor("grace").RedoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, redone.Outcome, redone.Message);
		Assert.AreEqual("2 - -", _host.Values);
	}

	// Rule 3: a record ends the redo that it contradicts.
	[TestMethod]
	public async Task ARecord_EndsTheRedoOfItsAuthorAndOfThePlacesItChanged_AndNoOther()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("grace", "r1/b", "2");
		_ = _host.Write("linus", "r2/a", "3");

		for (int undo = 0; undo < 3; undo++)
			_ = await Level.UndoAsync(TestContext.CancellationToken);

		_ = _host.Write("ada", "r1/b", "4");

		Assert.AreEqual("3", UndoTestHost.Show(Level.RedoSteps));

		_ = await Level.RedoAsync(TestContext.CancellationToken);

		Assert.AreEqual("- 4 3", _host.Values);
	}

	// Rule 4: a step that leaves takes its dependents along.
	[TestMethod]
	public async Task ARecord_ThatEndsAnUndoneStep_EndsWhatWasMadeOverIt()
	{
		_ = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("grace", "r1", "2");
		_ = await Level.UndoAsync(TestContext.CancellationToken);
		_ = await Level.UndoAsync(TestContext.CancellationToken);

		_ = _host.Write("ada", "r2/a", "3");

		Assert.IsEmpty(Level.RedoSteps, "The step of grace needs the one of ada, which nobody can do again.");
	}

	[TestMethod]
	public void TheDepth_CountsForEachAuthor_AndKeepsTheStepsOfOthersInOtherPlaces()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 2 });

		_ = host.Write("grace", "r1/b", "0");
		_ = host.Write("ada", "r1/a", "1");
		_ = host.Write("ada", "r1/a", "2");
		_ = host.Write("ada", "r1/a", "3");

		Assert.AreEqual("3 | 2 | 0", UndoTestHost.Show(host.Level.UndoSteps));
	}

	[TestMethod]
	public void AStepBeyondTheDepth_TakesTheOlderStepsOfItsPlaceAlong()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 2 });

		_ = host.Write("grace", "r1/a", "0");
		_ = host.Write("ada", "r1/a", "1");
		_ = host.Write("ada", "r1/a", "2");
		_ = host.Write("ada", "r1/a", "3");

		Assert.AreEqual("3 | 2", UndoTestHost.Show(host.Level.UndoSteps), "Nobody can undo the step of grace under one that stays.");
	}

	[TestMethod]
	public void AStepOfTwoHistories_ThatOneOfThemDrops_TakesTheOlderStepsOfTheOtherAlong()
	{
		UndoTracker tracker = new();
		UndoHistory a = tracker.CreateHistory("a.lua", new UndoHistoryOptions { MaxDepth = 2 });
		UndoHistory b = tracker.CreateHistory("b.lua");

		b.Record(new RecordingUndoEntry("typing in b"));
		tracker.RecordSpanning(new RecordingUndoEntry("rename"), [a, b]);
		b.Record(new RecordingUndoEntry("more typing in b"));

		a.Record(new RecordingUndoEntry("typing in a"));
		a.Record(new RecordingUndoEntry("more typing in a"));

		Assert.AreEqual("more typing in a | typing in a", UndoTestHost.Show(a.UndoSteps));
		Assert.AreEqual("more typing in b", UndoTestHost.Show(b.UndoSteps), "Nobody can undo the typing under a rename that stays.");
	}

	[TestMethod]
	public async Task AStepThatFoundItsChangeGone_LeavesAlone_BecauseTheOthersCheckThemselves()
	{
		UndoHistory history = new UndoTracker().CreateHistory("tree");

		history.Record(new RecordingUndoEntry("first") { ChecksContent = true });
		history.Record(new RecordingUndoEntry("second") { UndoReadiness = UndoReadiness.Obsolete("The item is gone.") });

		UndoResult refused = await history.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreEqual("first", UndoTestHost.Show(history.UndoSteps));
	}

	[TestMethod]
	public async Task CanRedo_TellsBeforeTheUndo_WhetherItLeavesARedo()
	{
		_ = _host.Write("ada", "r1/a", "1");
		UndoStep plain = Level.UndoSteps[0];

		using (UndoGroup group = _host.Tracker.BeginGroup("create", "ada"))
		{
			_ = _host.Write("ada", "r1/b", "2");
			_ = _host.Write("ada", "r2/a", "3", hasRedo: false);
		}

		UndoStep create = Level.UndoSteps[0];

		Assert.IsTrue(plain.CanRedo);
		Assert.IsFalse(create.CanRedo, "One entry of the group has no way back.");

		_ = await Level.UndoAsync(TestContext.CancellationToken);
		Assert.IsEmpty(Level.RedoSteps);

		_ = await Level.UndoAsync(TestContext.CancellationToken);
		Assert.IsTrue(plain.CanRedo, "The step waits for its redo.");

		Level.Clear();
		Assert.IsFalse(plain.CanRedo);
	}

	[TestMethod]
	public void CanRedo_OfAStepWithARecordInsideACapture_IsFalse()
	{
		UndoCaptureHandle<string[]> drag = _host.Capture("drag", "ada", "r1/a");
		_ = _host.Write("grace", "r1/a", "1");
		_host.Set("r1/a", "2");
		_ = drag.Commit();

		Assert.IsFalse(Level.UndoSteps.Single().CanRedo);
	}

	[TestMethod]
	public async Task AnUndoOfAStepWithoutARedo_KeepsTheRedoOfOtherPlaces()
	{
		_ = _host.Write("ada", "r1/a", "1", hasRedo: false);
		_ = _host.Write("ada", "r1/a", "2");
		_ = _host.Write("grace", "r2/a", "3");

		for (int undo = 0; undo < 3; undo++)
			_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("3", UndoTestHost.Show(Level.RedoSteps), "The second step of ada needs the first, which cannot be done again.");
	}

	// Rule 5: steps that lie over each other become one step.
	[TestMethod]
	public async Task TwoFlowsThatChangeOnePlaceInTurn_LeaveOneStepThatOnlyAnUndoForAllTakesBack()
	{
		UndoGroup group = _host.Open("group of linus", "linus");

		_ = _host.Write("linus", "r1/b", "1", group);
		_ = _host.Write("ada", "r1/b", "2");
		_ = _host.Write("linus", "r1/b", "3", group);
		group.Dispose();

		UndoStep joined = Level.UndoSteps.Single();

		Assert.AreSequenceEqual(["linus", "ada"], joined.Authors);
		Assert.AreSame(joined, Level.ForAuthor("ada").NextUndo);

		UndoResult refused = await Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.Contains("'linus'", refused.Message ?? string.Empty);
		Assert.AreEqual("- 3 -", _host.Values);

		UndoResult undone = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual("- - -", _host.Values);

		_ = await Level.RedoAsync(TestContext.CancellationToken);

		Assert.AreEqual("- 3 -", _host.Values);
	}

	[TestMethod]
	public async Task AJoinedStep_DisposesEachOfItsEntriesOnceWhenItLeaves()
	{
		RecordingUndoEntry[] entries = [new("1"), new("2"), new("3")];
		UndoGroup group = _host.Open("group of linus", "linus");

		Level.Record(entries[0], group);
		Level.Record(entries[1]);
		Level.Record(entries[2], group);
		group.Dispose();

		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.IsTrue(entries.All(entry => entry.DisposeCount == 0), "The step waits on the redo list.");

		_ = _host.Write("grace", null, "4");

		Assert.IsTrue(entries.All(entry => entry.DisposeCount == 1), "The record of grace ended the redo.");
	}

	[TestMethod]
	public async Task ACircleOverThreeSteps_BecomesOneStep()
	{
		UndoGroup group = _host.Open("group of linus", "linus");

		_ = _host.Write("linus", "r1/a", "1", group);
		_ = _host.Write("ada", "r1", "2");
		_ = _host.Write("grace", "r1/b", "3");
		_ = _host.Write("linus", "r1/b", "4", group);
		group.Dispose();

		Assert.AreSequenceEqual(["linus", "ada", "grace"], Level.UndoSteps.Single().Authors);

		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual("- - -", _host.Values);
	}

	[TestMethod]
	public async Task TwoGroupsThatWriteOnePlaceInTurn_KeepTheOlderStepsUnderThem()
	{
		_ = _host.Write("linus", null, "0");
		_ = _host.Write("grace", "r1/a", "1");

		UndoGroup first = _host.Open("group of ada", "ada");
		UndoGroup second = _host.Open("group of grace", "grace");

		_ = _host.Write("ada", "r1/a", "2", first);
		_ = _host.Write("grace", "r1/a", "3", second);
		_ = _host.Write("ada", "r1/a", "4", first);
		first.Dispose();
		second.Dispose();

		Assert.HasCount(3, Level.UndoSteps);

		foreach (string expected in new[] { "1 0 0", "0 0 0", "- - -" })
		{
			UndoResult undone = await Level.UndoAsync(TestContext.CancellationToken);

			Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
			Assert.AreEqual(expected, _host.Values);
		}
	}

	// Rule 6: a failure ends what it may have damaged.
	[TestMethod]
	public async Task AFailedUndo_EndsTheUndoneStepsOfItsPlaceToo()
	{
		_ = _host.Write("ada", "r1/b", "1", fails: true);
		_ = _host.Write("ada", "r1/b", "2");
		_ = _host.Write("grace", "r2/a", "3");

		_ = await Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);
		UndoResult failed = await Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Failed, failed.Outcome);
		Assert.IsEmpty(Level.RedoSteps, "The redo of the second step would run over a broken state.");
		Assert.AreEqual("3", UndoTestHost.Show(Level.UndoSteps), "The failure touched no other place.");
	}

	[TestMethod]
	public async Task AFailedUndoOfASavedStep_LosesTheSavedPoint()
	{
		_ = _host.Write("grace", "r1/b", "1", fails: true);
		Level.MarkSaved();

		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.IsTrue(Level.IsDirty, "The file does not hold what the failure left.");
	}

	// The places of a step count in each history on its own.
	[TestMethod]
	public async Task AStepThatChangesATextAndAPath_HoldsEachInItsOwnHistory()
	{
		_host.Tree.Record(new RecordingUndoEntry("move") { Author = "grace", Places = UndoPlaces.Of("r2/a") });

		using (_host.Tracker.BeginGroup("rename", "ada"))
		{
			Level.Record(new RecordingUndoEntry("text"));
			_host.Tree.Record(new RecordingUndoEntry("path") { Places = UndoPlaces.Of("r1/a") });
		}

		UndoResult undone = await _host.Tree.ForAuthor("grace").UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Applied, undone.Outcome, undone.Message);
		Assert.AreEqual("r1/a", _host.Tree.NextUndo?.Places.ToString());
		Assert.IsTrue(Level.NextUndo?.Places.IsEverything);
	}

	[TestMethod]
	public async Task AnUndoOfOneHistoryOnly_AfterASave_LeavesTheOthersClean()
	{
		using (_host.Tracker.BeginGroup("rename", "ada"))
		{
			Level.Record(new RecordingUndoEntry("text"));
			_host.Tree.Record(new RecordingUndoEntry("path"));
		}

		Level.MarkSaved();
		_host.Tree.MarkSaved();

		_ = await Level.UndoHereOnlyAsync(Level.UndoSteps[0], TestContext.CancellationToken);

		Assert.IsTrue(Level.IsDirty);
		Assert.IsFalse(_host.Tree.IsDirty, "The part that stayed is what the file holds.");
	}

	// Merges and amends.
	[TestMethod]
	public void ADragOfOneAuthor_StaysOneStepWhileOthersRecordElsewhere()
	{
		_ = _host.Write("ada", "r1/a", "1", key: "drag");
		_ = _host.Write("grace", "r2/a", "2");
		_ = _host.Write("ada", "r1/a", "3", key: "drag");

		Assert.AreEqual("1 | 2", UndoTestHost.Show(Level.UndoSteps));
	}

	[TestMethod]
	public void ADragOverTwoPlaces_IsAStepOfBoth()
	{
		_ = _host.Write("ada", "r1/a", "1", key: "drag");
		_ = _host.Write("ada", "r1/b", "2", key: "drag");

		Assert.HasCount(1, Level.UndoSteps);
		Assert.AreEqual(UndoPlaces.Of("r1/a", "r1/b").ToString(), Level.UndoSteps[0].Places.ToString());
	}

	[TestMethod]
	public async Task AMerge_ThatWouldReachUnderTheStepOfAnother_MakesAStepOfItsOwn()
	{
		_ = _host.Write("ada", "r1/a", "1", key: "drag");
		_ = _host.Write("linus", "r2/a", "2");
		_ = _host.Write("ada", "r2/a", "3", key: "drag");

		Assert.AreEqual("3 | 2 | 1", UndoTestHost.Show(Level.UndoSteps));

		UndoResult refused = await Level.ForAuthor("linus").UndoAsync(TestContext.CancellationToken);

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
	}

	[TestMethod]
	public async Task ASave_EndsTheDragOfEachAuthor()
	{
		_ = _host.Write("ada", "r1/a", "1", key: "drag");
		_ = _host.Write("grace", "r1/b", "2");
		Level.MarkSaved();

		_ = _host.Write("ada", "r2/a", "3", key: "drag");

		Assert.IsTrue(Level.IsDirty);

		_ = await Level.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);

		Assert.IsFalse(Level.IsDirty, "The saved state is one undo away.");
		Assert.AreEqual("1 2 -", _host.Values);
	}

	[TestMethod]
	public async Task AnAmend_EndsTheRedoOfItsAuthor()
	{
		IUndoEntry drag = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("ada", "r2/a", "2");
		_ = await Level.UndoAsync(TestContext.CancellationToken);

		Assert.IsTrue(Level.TryAmendNewest(drag, static () => { }));
		Assert.IsEmpty(Level.RedoSteps);
	}

	[TestMethod]
	public async Task AnAmend_GoesOnWhileTheRedoListHoldsTheStepsOfOthers()
	{
		IUndoEntry drag = _host.Write("ada", "r1/a", "1");
		_ = _host.Write("grace", "r2/a", "2");
		_ = await Level.ForAuthor("grace").UndoAsync(TestContext.CancellationToken);

		Assert.IsTrue(Level.TryAmendNewest(drag, static () => { }));
		Assert.HasCount(1, Level.RedoSteps);

		_ = _host.Write("grace", "r1/a", "3");

		Assert.IsFalse(Level.TryAmendNewest(drag, static () => { }), "A later step changed the place.");
	}

	// The limits.
	[TestMethod]
	public void TheDepth_CountsAJoinedStepForEachOfItsAuthors()
	{
		UndoTestHost host = new(new UndoHistoryOptions { MaxDepth = 2 });

		foreach (string author in new[] { "ada", "grace", "ada", "grace" })
			_ = host.Write(author, author == "ada" ? "r1/a" : "r1/b", author);

		UndoGroup first = host.Open("first", "ada");
		UndoGroup second = host.Open("second", "grace");

		_ = host.Write("ada", "r2/a", "1", first);
		_ = host.Write("grace", "r2/a", "2", second);
		_ = host.Write("ada", "r2/a", "3", first);
		first.Dispose();
		second.Dispose();

		Assert.HasCount(2, host.Level.ForAuthor("ada").UndoSteps);
		Assert.HasCount(2, host.Level.ForAuthor("grace").UndoSteps);
	}

	[TestMethod]
	[DataRow(true, DisplayName = "An amendment")]
	[DataRow(false, DisplayName = "A merge")]
	public void AnEntryThatGrew_BringsTheByteBudgetBack(bool isAmended)
	{
		UndoHistory history = new UndoTracker().CreateHistory("level", new UndoHistoryOptions { MaxEstimatedBytes = 5 });
		RecordingUndoEntry growing = new("growing") { Places = UndoPlaces.Of("r1/b"), EstimatedBytes = 1, MergesWith = _ => true };

		history.Record(new RecordingUndoEntry("old") { Places = UndoPlaces.Of("r1/a"), EstimatedBytes = 3 });
		history.Record(growing);

		if (isAmended)
			Assert.IsTrue(history.TryAmendNewest(growing, () => growing.EstimatedBytes = 9));
		else
		{
			growing.EstimatedBytes = 9;
			history.Record(new RecordingUndoEntry("more") { Places = UndoPlaces.Of("r1/b") });
		}

		Assert.AreEqual("growing", UndoTestHost.Show(history.UndoSteps));
	}

	[TestMethod]
	public async Task TheByteBudget_CountsTheUndoneSteps_AndDropsTheOldestOfAll()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level", new UndoHistoryOptions { MaxEstimatedBytes = 25 });

		history.Record(new RecordingUndoEntry("1") { Author = "ada", EstimatedBytes = 10, Places = UndoPlaces.Of("r1/a") });
		history.Record(new RecordingUndoEntry("2") { Author = "grace", EstimatedBytes = 10, Places = UndoPlaces.Of("r1/b") });
		_ = await history.ForAuthor("ada").UndoAsync(TestContext.CancellationToken);

		history.Record(new RecordingUndoEntry("3") { Author = "linus", EstimatedBytes = 10, Places = UndoPlaces.Of("r2/a") });

		Assert.IsEmpty(history.RedoSteps, "The undone step of ada was the oldest.");
		Assert.AreEqual("3 | 2", UndoTestHost.Show(history.UndoSteps));
	}

	[TestMethod]
	[DataRow("Zoom", "Align", "Zoom, Align")]
	[DataRow("Paint", "Paint", "Paint")]
	public void AJoinedStep_ShowsItsTextsAndAuthorsInTheOrderOfTheChanges_AndAnEqualTextOnce(string first, string second, string joined)
	{
		UndoGroup ofZoe = _host.Open(first, "zoe");
		UndoGroup ofAda = _host.Open(second, "ada");

		_ = _host.Write("zoe", "r1/a", "1", ofZoe);
		_ = _host.Write("ada", "r1/a", "2", ofAda);
		_ = _host.Write("zoe", "r1/a", "3", ofZoe);

		ofZoe.Dispose();
		ofAda.Dispose();

		Assert.AreEqual(joined, UndoTestHost.Show(Level.UndoSteps));
		Assert.AreSequenceEqual(["zoe", "ada"], Level.UndoSteps[0].Authors);
	}

	[TestMethod]
	public async Task AStepOverAnOpenGroupThatFoundItsChangeGone_LeavesTheGroupWhole()
	{
		UndoHistory history = _host.Tracker.CreateHistory("other");
		UndoGroup group = _host.Open("group", "ada");
		RecordingUndoEntry gone = new("over it") { Author = "bob", UndoReadiness = UndoReadiness.Obsolete("It is gone.") };

		history.Record(new RecordingUndoEntry("in the group") { ChecksContent = true }, group);
		history.Record(gone);

		_ = await _host.InFlowOf(group, () => history.UndoAsync(TestContext.CancellationToken));

		group.Dispose();
		Assert.AreEqual("group", UndoTestHost.Show(history.UndoSteps));
	}
}
