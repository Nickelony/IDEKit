namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoSpanningTests
{
	[TestMethod]
	public async Task UndoAsync_OfASpanningEntryBehindNewerEntries_IsRefusedAndNamesTheBlocker()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		List<string> log = [];

		RecordRename(tracker, a, b, log);

		b.Record(new RecordingUndoEntry("Typing 1", log));
		b.Record(new RecordingUndoEntry("Typing 2", log));

		UndoResult result = await a.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("Rename symbol", result.Description);
		Assert.AreSame(b, result.BlockingStep?.History);
		Assert.AreEqual("Typing 2", result.BlockingStep?.Description);
		Assert.AreEqual("Rename symbol", a.NextUndo?.Description);

		Assert.IsFalse(
			log.Exists(line => line.StartsWith("undo ", StringComparison.Ordinal)),
			"The history never undoes the blocking entries on its own."
		);
	}

	[TestMethod]
	public async Task UndoAsync_AfterTheBlockersWereUndone_RunsTheSpanningEntryAcrossEveryHistory()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		List<string> log = [];

		RecordRename(tracker, a, b, log);

		b.Record(new RecordingUndoEntry("Typing", log));

		Assert.AreEqual(UndoOutcome.Refused, (await a.UndoAsync()).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync()).Outcome);

		UndoResult result = await a.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.IsFalse(a.CanUndo);
		Assert.AreEqual("Rename symbol", a.NextRedo?.Description);
		Assert.AreEqual("Rename symbol", b.NextRedo?.Description);
		Assert.AreEqual(1, log.Count(line => line == "undo change a"));
		Assert.AreEqual(1, log.Count(line => line == "undo change b"));
	}

	[TestMethod]
	public async Task RedoAsync_OfASpanningEntry_RunsOnlyWhenItIsTheNewestRedoEntryOfEveryHistory()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		List<string> log = [];

		b.Record(new RecordingUndoEntry("Typing", log));

		RecordRename(tracker, a, b, log);

		// The rename goes first, then the typing before it, so the typing sits above the rename on the redo list of b.
		Assert.AreEqual(UndoOutcome.Applied, (await a.UndoAsync()).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync()).Outcome);

		UndoResult refused = await a.RedoAsync();

		Assert.AreEqual(UndoOutcome.Refused, refused.Outcome);
		Assert.AreSame(b, refused.BlockingStep?.History);
		Assert.AreEqual("Typing", refused.BlockingStep?.Description);

		Assert.AreEqual(UndoOutcome.Applied, (await b.RedoAsync()).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await a.RedoAsync()).Outcome);
		Assert.AreEqual("Rename symbol", b.NextUndo?.Description);
	}

	[TestMethod]
	public async Task Record_OnOneHistory_ClearsTheRedoListOfEveryHistoryTheSpanningEntryWasOn()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		RecordingUndoEntry childA = new("change a");
		RecordingUndoEntry childB = new("change b");

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(childA);
			b.Record(childB);
		}

		_ = await a.UndoAsync();

		Assert.IsTrue(b.CanRedo);

		a.Record(new RecordingUndoEntry("Typing"));

		Assert.IsFalse(a.CanRedo);
		Assert.IsFalse(b.CanRedo, "The entry cannot be done again as a whole.");
		Assert.AreEqual(1, childA.DisposeCount);
		Assert.AreEqual(1, childB.DisposeCount);
	}

	[TestMethod]
	public void Eviction_OfASpanningEntry_RemovesItFromEveryHistory()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua", new UndoHistoryOptions { MaxDepth = 1 });
		UndoHistory b = tracker.CreateHistory("b.lua");

		RecordingUndoEntry childB = new("change b");

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a"));
			b.Record(childB);
		}

		a.Record(new RecordingUndoEntry("Typing"));

		Assert.IsFalse(b.CanUndo, "An entry that one history dropped cannot undo as a whole.");
		Assert.AreEqual(1, childB.DisposeCount);
	}

	[TestMethod]
	public void Barrier_RemovesASpanningEntryFromEveryHistory()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		RecordRename(tracker, a, b, log: []);

		a.RecordBarrier("a permanent delete");

		Assert.IsFalse(a.CanUndo);
		Assert.IsFalse(b.CanUndo);
	}

	[TestMethod]
	public void RemoveHistory_RemovesItsSpanningEntriesFromTheOtherHistories()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		List<string> log = [];

		RecordRename(tracker, a, b, log);

		tracker.RemoveHistory("a.lua");

		Assert.IsFalse(b.CanUndo);

		Assert.Contains("dispose change a", log);
		Assert.Contains("dispose change b", log);
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_UndoesThePartOfThisHistoryAndLeavesTheRestBelowTheBlockers()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		List<string> log = [];

		RecordRename(tracker, a, b, log);

		b.Record(new RecordingUndoEntry("Typing", log));

		Assert.AreEqual(UndoOutcome.Refused, (await a.UndoAsync()).Outcome);

		log.Clear();
		UndoResult result = await a.UndoHereOnlyAsync(a.UndoSteps[0]);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreSequenceEqual(["check-undo change a", "undo change a"], log);

		Assert.IsFalse(a.CanUndo);
		Assert.AreEqual("Rename symbol", a.NextRedo?.Description);

		Assert.AreSequenceEqual(["Typing", "Rename symbol"], [.. b.UndoSteps.Select(step => step.Description)]);

		log.Clear();

		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync()).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync()).Outcome);

		Assert.AreSequenceEqual(["check-undo Typing", "undo Typing", "check-undo change b", "undo change b"], log);

		log.Clear();

		Assert.AreEqual(UndoOutcome.Applied, (await a.RedoAsync()).Outcome);
		Assert.AreSequenceEqual(["check-redo change a", "redo change a"], log, "The part of the first history redoes alone.");
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_FreesTheOtherHistoriesWhileThePartRuns()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		GatedUndoEntry gated = new("change a");

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(gated);
			b.Record(new RecordingUndoEntry("change b"));
		}

		ValueTask<UndoResult> part = a.UndoHereOnlyAsync(a.UndoSteps[0]);
		await gated.UndoStarted;

		ValueTask<UndoResult> other = b.UndoAsync();
		bool isFree = other.IsCompleted;

		gated.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await part).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await other).Outcome);
		Assert.IsTrue(isFree, "The rest of the step belongs to the other history alone, so its undo does not wait.");
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_WhenThePartIsBlocked_RefusesAndLeavesTheStepWhole()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		List<string> log = [];

		RecordingUndoEntry changeA = new("change a", log) { UndoReadiness = UndoReadiness.Blocked("a.lua is busy.") };
		RecordingUndoEntry changeB = new("change b", log);

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(changeA);
			b.Record(changeB);
		}

		b.Record(new RecordingUndoEntry("Typing", log));

		UndoResult result = await a.UndoHereOnlyAsync(a.UndoSteps[0]);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.Contains("a.lua is busy.", result.Message!);

		Assert.AreSequenceEqual(["Rename symbol"], [.. a.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Typing", "Rename symbol"], [.. b.UndoSteps.Select(step => step.Description)]);

		changeA.UndoReadiness = UndoReadiness.Ready;

		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync()).Outcome);

		Assert.AreEqual(
			UndoOutcome.Applied,
			(await b.UndoAsync()).Outcome,
			"The step is still one step of both histories, so undoing it from b takes back both parts."
		);

		Assert.IsFalse(a.CanUndo);
		Assert.AreEqual("Rename symbol", a.NextRedo?.Description);

		Assert.Contains("undo change a", log);
		Assert.Contains("undo change b", log);
	}

	// The first entry of the part ends the run without a change, so the step is whole again.
	[TestMethod]
	[DataRow("refused")]
	[DataRow("canceled")]
	public async Task UndoHereOnlyAsync_WhoseEntryChangesNothing_LeavesTheStepWhole(string end)
	{
		UndoTracker tracker = new();
		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");
		using CancellationTokenSource source = new();

		RecordingUndoEntry changeA = new("change a")
		{
			UndoFailure = end == "refused" ? new UndoRefusedException(UndoReadiness.Blocked("The file is in use.")) : new OperationCanceledException(source.Token),
			OnUndo = source.Cancel,
		};

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(changeA);
			b.Record(new RecordingUndoEntry("change b"));
		}

		UndoStep inA = a.UndoSteps[0];
		UndoStep inB = b.UndoSteps[0];

		UndoResult result = await a.UndoHereOnlyAsync(inA, source.Token);

		Assert.AreEqual(end == "refused" ? UndoOutcome.Refused : UndoOutcome.Canceled, result.Outcome);
		Assert.AreSame(inA, a.UndoSteps[0], "A host that holds the step can go on with it.");
		Assert.AreSame(inB, b.UndoSteps[0]);

		Assert.AreSame(inA.Node, inB.Node, "The undo in the other history takes back both parts.");
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_WhoseEntryChangesNothing_LeavesTheRestAlone_WhenAnotherFlowTookItBack()
	{
		UndoTracker tracker = new();
		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(
				UndoEntryFactory.Create(
					"change a",
					async _ =>
					{
						started.SetResult();
						await gate.Task;
						throw new UndoRefusedException(UndoReadiness.Blocked("The file is in use."));
					},
					_ => ValueTask.CompletedTask
				)
			);

			b.Record(new RecordingUndoEntry("change b"));
		}

		ValueTask<UndoResult> part = a.UndoHereOnlyAsync(a.UndoSteps[0]);
		await started.Task;

		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync()).Outcome);

		gate.SetResult();

		Assert.AreEqual(UndoOutcome.Refused, (await part).Outcome);
		Assert.AreEqual("Rename symbol", UndoTestHost.Show(a.UndoSteps));
		Assert.AreEqual("Rename symbol", UndoTestHost.Show(b.RedoSteps));
	}

	// The failure cuts the step although no entry ran, and the rest lies under what ended the other history meanwhile.
	[TestMethod]
	public async Task UndoHereOnlyAsync_WhoseCheckThrows_AfterTheOtherHistoryEnded_LeavesNoPart()
	{
		UndoTracker tracker = new();
		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");
		RecordingUndoEntry changeB = new("change b");

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(
				new RecordingUndoEntry("change a")
				{
					UndoCheck = () =>
					{
						b.RecordBarrier("a reload");
						throw new InvalidOperationException("The check has a defect.");
					},
				}
			);

			b.Record(changeB);
		}

		UndoResult result = await a.UndoHereOnlyAsync(a.UndoSteps[0]);

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.IsEmpty(a.UndoSteps);
		Assert.IsEmpty(b.UndoSteps);
		Assert.AreEqual(1, changeB.DisposeCount);
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_LetsTheOtherHistoryRecordAndUndoWhileThePartRuns()
	{
		UndoTracker tracker = new();
		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");
		GatedUndoEntry gated = new("change a");

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(gated);
			b.Record(new RecordingUndoEntry("change b"));
		}

		ValueTask<UndoResult> part = a.UndoHereOnlyAsync(a.UndoSteps[0]);
		await gated.UndoStarted;

		b.Record(new RecordingUndoEntry("typed"));

		Assert.AreEqual("typed | Rename symbol", UndoTestHost.Show(b.UndoSteps));
		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync()).Outcome);

		gated.ReleaseUndo();
		Assert.AreEqual(UndoOutcome.Applied, (await part).Outcome);
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_OfAnEntryThatIsNoGroup_IsRefused()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		tracker.RecordSpanning(new RecordingUndoEntry("One change"), [a, b]);

		UndoResult result = await a.UndoHereOnlyAsync(a.UndoSteps[0]);

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("One change", a.NextUndo?.Description);
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_OfAPlainEntry_UndoesIt()
	{
		UndoHistory history = new UndoTracker().CreateHistory("a.lua");

		history.Record(new RecordingUndoEntry("Typing"));

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoHereOnlyAsync(history.UndoSteps[0])).Outcome);
	}

	[TestMethod]
	public async Task Discard_DropsTheStepFromEveryHistoryWithoutRunningItAndEndsTheOlderEntries()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		List<string> log = [];

		a.Record(new RecordingUndoEntry("Older a", log));
		b.Record(new RecordingUndoEntry("Older b", log));

		RecordRename(tracker, a, b, log);

		b.Record(new RecordingUndoEntry("Typing", log));

		a.Discard(a.UndoSteps[0], "a discarded rename");

		Assert.DoesNotContain("undo change a", log);

		Assert.Contains("dispose change a", log);
		Assert.Contains("dispose Older a", log);
		Assert.Contains("dispose Older b", log);

		Assert.IsFalse(a.CanUndo);
		Assert.AreSequenceEqual(["Typing"], [.. b.UndoSteps.Select(step => step.Description)], "The entries above it stay.");

		UndoResult nothing = await a.UndoAsync();

		Assert.AreEqual(UndoOutcome.NothingToApply, nothing.Outcome);
		Assert.AreEqual("Nothing to undo after a discarded rename.", nothing.Message);

		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync()).Outcome);

		UndoResult after = await b.UndoAsync();

		Assert.AreEqual("Nothing to undo after a discarded rename.", after.Message);
	}

	[TestMethod]
	public async Task RecordSpanning_RecordsOneEntryOnSeveralHistories()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		List<string> log = [];

		tracker.RecordSpanning(new RecordingUndoEntry("One change", log), [b, a]);

		Assert.AreEqual("One change", a.NextUndo?.Description);
		Assert.AreEqual("One change", b.NextUndo?.Description);

		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync()).Outcome);
		Assert.AreEqual(1, log.Count(line => line == "undo One change"));
		Assert.IsFalse(a.CanUndo);
	}

	[TestMethod]
	public void RecordSpanning_RejectsAHistoryOfAnotherTrackerAndAnEmptyList()
	{
		UndoTracker tracker = new();
		UndoHistory foreign = new UndoTracker().CreateHistory("other");

		Assert.ThrowsExactly<ArgumentException>(() => tracker.RecordSpanning(new RecordingUndoEntry("a"), [foreign]));
		Assert.ThrowsExactly<ArgumentException>(() => tracker.RecordSpanning(new RecordingUndoEntry("a"), []));
	}

	[TestMethod]
	public async Task RecordSpanning_OverAHistoryThatKeepsNoSteps_ShowsTheStepInTheOtherOneOnly()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory off = tracker.CreateHistory("off", new UndoHistoryOptions { MaxDepth = 0 });
		int eventCount = 0;

		off.StepChanged += (_, _) => eventCount++;
		tracker.RecordSpanning(new RecordingUndoEntry("One change"), [a, off]);

		Assert.IsTrue(a.CanUndo);
		Assert.IsFalse(off.CanUndo);
		Assert.IsEmpty(off.UndoSteps);

		Assert.AreEqual(UndoOutcome.NothingToApply, (await off.UndoAsync()).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await a.UndoAsync()).Outcome);

		Assert.IsTrue(a.CanRedo);
		Assert.IsFalse(off.CanRedo);
		Assert.AreEqual(0, eventCount, "The history shows no step, so it tells of none.");
	}

	[TestMethod]
	public async Task RecordSpanning_OverARemovedHistory_IsAStepOfTheOthersAlone()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory removed = tracker.CreateHistory("b.lua");
		int eventCount = 0;

		removed.StepChanged += (_, _) => eventCount++;
		tracker.RemoveHistory("b.lua");

		RecordingUndoEntry rename = new("rename");
		tracker.RecordSpanning(rename, [a, removed]);

		Assert.IsEmpty(removed.UndoSteps);
		Assert.IsTrue(a.TryAmendNewest(rename, static () => { }), "The step is on one history alone.");

		Assert.AreEqual(UndoOutcome.Applied, (await a.UndoAsync()).Outcome);
		Assert.IsEmpty(removed.RedoSteps);
		Assert.AreEqual(0, eventCount);
	}

	[TestMethod]
	public async Task TheUndoOfAStep_ChangesTheSavedStateOfAHistoryThatKeepsNoSteps()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory off = tracker.CreateHistory("off", new UndoHistoryOptions { MaxDepth = 0 });

		tracker.RecordSpanning(new RecordingUndoEntry("One change"), [a, off]);
		off.MarkSaved();

		Assert.AreEqual(UndoOutcome.Applied, (await a.UndoAsync()).Outcome);
		Assert.IsTrue(off.IsDirty, "The undo changed both documents.");

		Assert.AreEqual(UndoOutcome.Applied, (await a.RedoAsync()).Outcome);
		Assert.IsFalse(off.IsDirty);
	}

	[TestMethod]
	[DataRow("r1", false, DisplayName = "at the place of the step")]
	[DataRow("r2", true, DisplayName = "at another place")]
	public void ARecordInAHistoryThatKeepsNoSteps_EndsTheStepsThatItLiesOver(string place, bool isKept)
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory off = tracker.CreateHistory("off", new UndoHistoryOptions { MaxDepth = 0 });

		tracker.RecordSpanning(new RecordingUndoEntry("One change") { Places = UndoPlaces.Of("r1") }, [a, off]);
		off.Record(new RecordingUndoEntry("Typing") { Places = UndoPlaces.Of(place) });

		Assert.AreEqual(isKept, a.CanUndo, "An undo of the step would write over a change that no list holds.");
	}

	[TestMethod]
	public async Task AStepInTheWay_IsShownInAHistoryThatKeepsSteps()
	{
		UndoTracker tracker = new();

		UndoHistory off = tracker.CreateHistory("off", new UndoHistoryOptions { MaxDepth = 0 });
		UndoHistory a = tracker.CreateHistory("a.lua");

		tracker.RecordSpanning(new RecordingUndoEntry("first") { Author = "ada" }, [off, a]);
		tracker.RecordSpanning(new RecordingUndoEntry("second") { Author = "grace" }, [off, a]);

		UndoResult result = await a.ForAuthor("ada").UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreSame(a.UndoSteps[0], result.BlockingStep);
	}

	// The author of the group decides, as for every change of a group.
	[TestMethod]
	public async Task ARecordOfAGroupInAHistoryThatKeepsNoSteps_LeavesTheRedoOfOthersElsewhere()
	{
		UndoTracker tracker = new();

		UndoHistory off = tracker.CreateHistory("off", new UndoHistoryOptions { MaxDepth = 0 });
		UndoHistory level = tracker.CreateHistory("level");

		tracker.RecordSpanning(new RecordingUndoEntry("rename") { Places = UndoPlaces.Of("lights") }, [off, level]);
		_ = await level.UndoAsync();

		using (tracker.BeginGroup("batch", "ada"))
			off.Record(new RecordingUndoEntry("child") { Places = UndoPlaces.Of("walls") });

		Assert.AreEqual("rename", UndoTestHost.Show(level.RedoSteps));
	}

	[TestMethod]
	public void BarrierDescription_OfAHistoryThatKeepsNoSteps_ShowsOverAStepThatItShares()
	{
		UndoTracker tracker = new();

		UndoHistory off = tracker.CreateHistory("off", new UndoHistoryOptions { MaxDepth = 0 });
		UndoHistory level = tracker.CreateHistory("level");

		tracker.RecordSpanning(new RecordingUndoEntry("rename") { Places = UndoPlaces.Of("lights") }, [off, level]);
		off.RecordBarrier("Reload", UndoPlaces.Of("walls"));

		Assert.IsEmpty(off.UndoSteps);
		Assert.AreEqual("Reload", off.BarrierDescription);
	}

	[TestMethod]
	public void AHistoryThatKeepsNoSteps_LeavesTheStepsThatItSharesToTheLimitsOfTheOthers()
	{
		UndoTracker tracker = new();

		UndoHistory off = tracker.CreateHistory("off", new UndoHistoryOptions { MaxDepth = 0 });
		UndoHistory a = tracker.CreateHistory("a.lua", new UndoHistoryOptions { MaxDepth = 2 });

		foreach (string description in (string[])["first", "second", "third"])
			tracker.RecordSpanning(new RecordingUndoEntry(description), [off, a]);

		Assert.AreEqual("third | second", UndoTestHost.Show(a.UndoSteps));
	}

	[TestMethod]
	public async Task AStepThatRuns_IsNamedAsTheHolder_AsAHistoryShowsItThatKeepsSteps()
	{
		UndoTracker tracker = new();

		UndoHistory off = tracker.CreateHistory("off", new UndoHistoryOptions { MaxDepth = 0 });
		UndoHistory a = tracker.CreateHistory("a.lua");
		GatedUndoEntry gated = new("One change");

		tracker.RecordSpanning(gated, [off, a]);
		UndoStep step = a.UndoSteps[0];

		ValueTask<UndoResult> running = a.UndoAsync();
		await gated.UndoStarted;

		Assert.IsFalse(off.TryBeginGroup("Typing", UndoPlaces.Everything, out _, out UndoStep? holder));
		Assert.AreSame(step, holder, "The history without steps shows none that a host could name.");

		gated.ReleaseUndo();
		Assert.AreEqual(UndoOutcome.Applied, (await running).Outcome);
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_OfAGroupOverThreeHistories_LeavesAnEntryInEachOtherHistory()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");
		UndoHistory c = tracker.CreateHistory("c.lua");

		List<string> log = [];

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a", log));
			b.Record(new RecordingUndoEntry("change b", log));
			c.Record(new RecordingUndoEntry("change c", log));
		}

		c.Record(new RecordingUndoEntry("Typing", log));

		log.Clear();
		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoHereOnlyAsync(b.UndoSteps[0])).Outcome);

		Assert.AreSequenceEqual(["check-undo change b", "undo change b"], log);

		Assert.AreEqual("Rename symbol", a.NextUndo?.Description);
		Assert.AreEqual("Rename symbol", b.NextRedo?.Description);

		Assert.AreSequenceEqual(["Typing", "Rename symbol"], [.. c.UndoSteps.Select(step => step.Description)]);

		log.Clear();

		Assert.AreEqual(UndoOutcome.Applied, (await a.UndoAsync()).Outcome);
		Assert.AreSequenceEqual(["check-undo change a", "undo change a"], log, "The part of the first history no longer spans.");
	}

	[TestMethod]
	public async Task UndoAsync_OfASpanningEntry_HoldsTheLaneOfEveryHistoryItSpans()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		GatedUndoEntry gated = new("gated child");

		b.Record(new RecordingUndoEntry("Older typing"));

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a"));
			b.Record(gated);
		}

		Task<UndoResult> spanning = a.UndoAsync().AsTask();
		await gated.UndoStarted.WaitAsync(TimeSpan.FromSeconds(10));

		Task<UndoResult> behind = b.UndoAsync().AsTask();

		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.IsFalse(behind.IsCompleted, "The run on the second history waits for the lane that the spanning run holds.");

		gated.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await spanning.WaitAsync(TimeSpan.FromSeconds(10))).Outcome);

		UndoResult second = await behind.WaitAsync(TimeSpan.FromSeconds(10));

		Assert.AreEqual("Older typing", second.Description);
		Assert.AreEqual(UndoOutcome.Applied, second.Outcome);
	}

	[TestMethod]
	public async Task UndoAsync_OnARemovedHistory_ReportsNothingToApply()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("a.lua");

		history.Record(new RecordingUndoEntry("Typing"));
		tracker.RemoveHistory("a.lua");

		Assert.AreEqual(UndoOutcome.NothingToApply, (await history.UndoAsync()).Outcome);
	}

	[TestMethod]
	public async Task ClearOwnEntries_DropsTheEntriesOfOneHistoryAndKeepsTheSpanningOnes()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		List<string> log = [];

		a.Record(new RecordingUndoEntry("Typing 1", log));

		RecordRename(tracker, a, b, log);

		a.Record(new RecordingUndoEntry("Typing 2", log));
		a.ClearOwnEntries();

		Assert.AreSequenceEqual(["Rename symbol"], [.. a.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual(["Rename symbol"], [.. b.UndoSteps.Select(step => step.Description)]);

		Assert.AreEqual(1, log.Count(line => line == "dispose Typing 1"));
		Assert.AreEqual(1, log.Count(line => line == "dispose Typing 2"));
		Assert.IsTrue(a.IsDirty);

		Assert.AreEqual(UndoOutcome.Applied, (await a.UndoAsync()).Outcome);
	}

	[TestMethod]
	public async Task ClearOwnEntries_AlsoDropsTheOwnEntriesOfTheRedoList()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("a.lua");

		history.Record(new RecordingUndoEntry("Typing"));

		_ = await history.UndoAsync();

		history.ClearOwnEntries();

		Assert.IsFalse(history.CanUndo);
		Assert.IsFalse(history.CanRedo);
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_CanceledByItsEntryAfterAnotherPartWasUndone_LeavesThePartsApart()
	{
		UndoTestHost host = new();
		UndoHistory third = host.Tracker.CreateHistory("third");
		using CancellationTokenSource source = new();

		async ValueTask UndoTreeAndGiveUpAsync(CancellationToken cancellationToken)
		{
			_ = await host.InOwnFlow(() => host.Tree.UndoAsync(CancellationToken.None).AsTask());
			await source.CancelAsync();
			cancellationToken.ThrowIfCancellationRequested();
		}

		using (host.Tracker.BeginGroup("group"))
		{
			host.Level.Record(UndoEntryFactory.Create("in level", UndoTreeAndGiveUpAsync, _ => ValueTask.CompletedTask, UndoPlaces.Of("r1/a")));
			_ = host.Write(null, "r1/b", "in tree", history: host.Tree);
			_ = host.Write(null, "r2/a", "in third", history: third);
		}

		UndoResult result = await host.Level.UndoHereOnlyAsync(host.Level.NextUndo!, source.Token);

		Assert.AreEqual(UndoOutcome.Canceled, result.Outcome);
		Assert.AreEqual((true, false, true), (host.Level.CanUndo, host.Tree.CanUndo, third.CanUndo));
		Assert.AreEqual("- - in third", host.Values);

		Assert.AreEqual(UndoOutcome.Applied, (await host.Tree.RedoAsync(CancellationToken.None)).Outcome);
		Assert.AreEqual("- in tree in third", host.Values);
		Assert.IsTrue(host.Level.CanUndo);
	}

	[TestMethod]
	public async Task AStepThatAHostHolds_StandsForThePartThatRemains_AfterAnotherPartWasUndone()
	{
		UndoTestHost host = new();

		using (host.Tracker.BeginGroup("group"))
		{
			_ = host.Write(null, "r1/a", "in level");
			_ = host.Write(null, "r1/b", "in tree", history: host.Tree);
		}

		UndoStep held = host.Level.UndoSteps[0];
		_ = await host.Tree.UndoHereOnlyAsync(host.Tree.UndoSteps[0]);

		Assert.AreSame(held, host.Level.UndoSteps[0]);
		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.UndoAsync(held)).Outcome);
		Assert.AreEqual("- - -", host.Values);
	}

	[TestMethod]
	public async Task ACaptureAtThePlaceOfASpanningEntryWhileItRuns_IsNoStep()
	{
		UndoTestHost host = new();
		GatedUndoEntry gated = new("spanning") { Places = UndoPlaces.Of("r1/a") };

		host.Tracker.RecordSpanning(gated, [host.Level, host.Tree]);

		Task<UndoResult> run = host.InOwnFlow(() => host.Tree.UndoAsync(CancellationToken.None).AsTask());
		await gated.UndoStarted.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None);

		UndoCaptureHandle<string[]> capture = host.Capture("capture", "bob", "r1/a");
		host.Set("r1/a", "mine");

		Assert.AreNotEqual(UndoCaptureOutcome.Recorded, capture.Commit());

		gated.ReleaseUndo();
		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		Assert.IsFalse(host.Level.CanUndo);
	}

	private static void RecordRename(UndoTracker tracker, UndoHistory a, UndoHistory b, List<string> log)
	{
		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a", log));
			b.Record(new RecordingUndoEntry("change b", log));
		}
	}
}
