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
		Assert.AreSame(b, result.BlockingHistory);
		Assert.AreEqual("Typing 2", result.BlockingDescription);
		Assert.AreEqual(2, result.BlockingEntryCount);
		Assert.AreEqual("Rename symbol", a.NextUndoDescription);
		Assert.IsFalse(log.Exists(line => line.StartsWith("undo ", StringComparison.Ordinal)), "The history never undoes the blocking entries on its own.");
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
		Assert.AreEqual("Rename symbol", a.NextRedoDescription);
		Assert.AreEqual("Rename symbol", b.NextRedoDescription);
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
		Assert.AreSame(b, refused.BlockingHistory);
		Assert.AreEqual("Typing", refused.BlockingDescription);
		Assert.AreEqual(1, refused.BlockingEntryCount);

		Assert.AreEqual(UndoOutcome.Applied, (await b.RedoAsync()).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await a.RedoAsync()).Outcome);
		Assert.AreEqual("Rename symbol", b.NextUndoDescription);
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

		CollectionAssert.Contains(log, "dispose change a");
		CollectionAssert.Contains(log, "dispose change b");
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
		UndoResult result = await a.UndoHereOnlyAsync();

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		CollectionAssert.AreEqual(new[] { "check-undo change a", "undo change a" }, log);

		Assert.IsFalse(a.CanUndo);
		Assert.AreEqual("Rename symbol", a.NextRedoDescription);

		CollectionAssert.AreEqual(new[] { "Typing", "Rename symbol" }, b.UndoDescriptions.ToArray());

		log.Clear();

		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync()).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync()).Outcome);

		CollectionAssert.AreEqual(new[] { "check-undo Typing", "undo Typing", "check-undo change b", "undo change b" }, log);

		log.Clear();
		Assert.AreEqual(UndoOutcome.Applied, (await a.RedoAsync()).Outcome);
		CollectionAssert.AreEqual(new[] { "check-redo change a", "redo change a" }, log, "The part of the first history redoes alone.");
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

		UndoResult result = await a.UndoHereOnlyAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		StringAssert.Contains(result.Message, "a.lua is busy.");

		CollectionAssert.AreEqual(new[] { "Rename symbol" }, a.UndoDescriptions.ToArray());
		CollectionAssert.AreEqual(new[] { "Typing", "Rename symbol" }, b.UndoDescriptions.ToArray());

		changeA.UndoReadiness = UndoReadiness.Ready;

		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync()).Outcome);
		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync()).Outcome, "The step is still one step of both histories, so undoing it from b takes back both parts.");
		Assert.IsFalse(a.CanUndo);
		Assert.AreEqual("Rename symbol", a.NextRedoDescription);

		CollectionAssert.Contains(log, "undo change a");
		CollectionAssert.Contains(log, "undo change b");
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_OfAnEntryThatIsNoGroup_IsRefused()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		tracker.RecordSpanning(new RecordingUndoEntry("One change"), [a, b]);

		UndoResult result = await a.UndoHereOnlyAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("One change", a.NextUndoDescription);
	}

	[TestMethod]
	public async Task UndoHereOnlyAsync_OfAPlainEntry_UndoesIt()
	{
		UndoHistory history = new UndoTracker().CreateHistory("a.lua");

		history.Record(new RecordingUndoEntry("Typing"));

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoHereOnlyAsync()).Outcome);
	}

	[TestMethod]
	public async Task DiscardNewest_DropsTheEntryFromEveryHistoryWithoutRunningItAndEndsTheOlderEntries()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		List<string> log = [];

		a.Record(new RecordingUndoEntry("Older a", log));
		b.Record(new RecordingUndoEntry("Older b", log));

		RecordRename(tracker, a, b, log);

		b.Record(new RecordingUndoEntry("Typing", log));

		a.DiscardNewest("a discarded rename");

		CollectionAssert.DoesNotContain(log, "undo change a");

		CollectionAssert.Contains(log, "dispose change a");
		CollectionAssert.Contains(log, "dispose Older a");
		CollectionAssert.Contains(log, "dispose Older b");

		Assert.IsFalse(a.CanUndo);
		CollectionAssert.AreEqual(new[] { "Typing" }, b.UndoDescriptions.ToArray(), "The entries above it stay.");

		UndoResult nothing = await a.UndoAsync();

		Assert.AreEqual(UndoOutcome.NothingToApply, nothing.Outcome);
		Assert.AreEqual("Nothing to undo after a discarded rename.", nothing.Message);

		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoAsync()).Outcome);

		UndoResult after = await b.UndoAsync();

		Assert.AreEqual("Nothing to undo after a discarded rename.", after.Message);
	}

	[TestMethod]
	public void DiscardNewest_OfAnEmptyHistory_DoesNothing()
	{
		UndoHistory history = new UndoTracker().CreateHistory("a.lua");

		history.DiscardNewest("a discard");

		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task RecordSpanning_RecordsOneEntryOnSeveralHistories()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		List<string> log = [];

		tracker.RecordSpanning(new RecordingUndoEntry("One change", log), [b, a]);

		Assert.AreEqual("One change", a.NextUndoDescription);
		Assert.AreEqual("One change", b.NextUndoDescription);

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
	public void RecordSpanning_LeavesOutAHistoryThatKeepsNothing()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory off = tracker.CreateHistory("off", new UndoHistoryOptions { MaxDepth = 0 });

		tracker.RecordSpanning(new RecordingUndoEntry("One change"), [a, off]);

		Assert.IsTrue(a.CanUndo);
		Assert.IsFalse(off.CanUndo);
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
		Assert.AreEqual(UndoOutcome.Applied, (await b.UndoHereOnlyAsync()).Outcome);

		CollectionAssert.AreEqual(new[] { "check-undo change b", "undo change b" }, log);

		Assert.AreEqual("Rename symbol", a.NextUndoDescription);
		Assert.AreEqual("Rename symbol", b.NextRedoDescription);

		CollectionAssert.AreEqual(new[] { "Typing", "Rename symbol" }, c.UndoDescriptions.ToArray());

		log.Clear();
		Assert.AreEqual(UndoOutcome.Applied, (await a.UndoAsync()).Outcome);
		CollectionAssert.AreEqual(new[] { "check-undo change a", "undo change a" }, log, "The part of the first history no longer spans.");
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

		CollectionAssert.AreEqual(new[] { "Rename symbol" }, a.UndoDescriptions.ToArray());
		CollectionAssert.AreEqual(new[] { "Rename symbol" }, b.UndoDescriptions.ToArray());

		Assert.AreEqual(1, log.Count(line => line == "dispose Typing 1"));
		Assert.AreEqual(1, log.Count(line => line == "dispose Typing 2"));
		Assert.IsTrue(a.HasUnsavedChanges);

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

	private static void RecordRename(UndoTracker tracker, UndoHistory a, UndoHistory b, List<string> log)
	{
		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a", log));
			b.Record(new RecordingUndoEntry("change b", log));
		}
	}
}
