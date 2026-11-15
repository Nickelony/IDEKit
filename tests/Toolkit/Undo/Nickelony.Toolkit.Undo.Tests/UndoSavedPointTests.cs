namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoSavedPointTests
{
	[TestMethod]
	public void NewHistory_StartsAtItsSavedPoint()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		Assert.IsFalse(history.HasUnsavedChanges);
	}

	[TestMethod]
	public void MarkUnsaved_ForADocumentWithNoFileYet_ReportsUnsavedChanges()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.MarkUnsaved();

		Assert.IsTrue(history.HasUnsavedChanges);

		history.MarkSaved();

		Assert.IsFalse(history.HasUnsavedChanges);
	}

	[TestMethod]
	public async Task ClearOwnEntries_KeepsTheSavedPointOfAHistoryThatIsAtIt_AndAnUndoAndARedoReturnToIt()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a"));
			b.Record(new RecordingUndoEntry("change b"));
		}

		a.ClearOwnEntries();
		a.MarkSaved();

		Assert.IsFalse(a.HasUnsavedChanges);

		_ = await a.UndoAsync();

		Assert.IsTrue(a.HasUnsavedChanges);

		_ = await a.RedoAsync();

		Assert.IsFalse(a.HasUnsavedChanges, "The redo returned to the state that was saved.");
	}

	[TestMethod]
	public void ClearOwnEntries_KeepsTheSavedPointWhileTheHistoryIsAtItAndDropsItOtherwise()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a"));
			b.Record(new RecordingUndoEntry("change b"));
		}

		a.Record(new RecordingUndoEntry("Typing"));
		a.MarkSaved();
		a.ClearOwnEntries();

		Assert.IsFalse(a.HasUnsavedChanges, "The document kept its text, so it still is the saved one.");

		a.Record(new RecordingUndoEntry("More typing"));
		a.ClearOwnEntries();

		Assert.IsTrue(a.HasUnsavedChanges, "The history was past its saved point when the entries went.");
	}

	[TestMethod]
	public async Task UndoBackToTheSavedEntry_ReportsNoUnsavedChanges_AndARedoPastItReportsSome()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.MarkSaved();

		Assert.IsFalse(history.HasUnsavedChanges);

		history.Record(new RecordingUndoEntry("b"));

		Assert.IsTrue(history.HasUnsavedChanges);

		_ = await history.UndoAsync();

		Assert.IsFalse(history.HasUnsavedChanges, "The undo returned to the saved entry.");

		_ = await history.RedoAsync();

		Assert.IsTrue(history.HasUnsavedChanges);
	}

	[TestMethod]
	public async Task RedoBackToTheSavedEntry_ReportsNoUnsavedChanges()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.Record(new RecordingUndoEntry("b"));

		history.MarkSaved();

		_ = await history.UndoAsync();

		Assert.IsTrue(history.HasUnsavedChanges);

		_ = await history.RedoAsync();

		Assert.IsFalse(history.HasUnsavedChanges);
	}

	[TestMethod]
	public async Task UndoEverything_ReachesTheStateOfTheOpenedFile()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.Record(new RecordingUndoEntry("b"));

		Assert.IsTrue(history.HasUnsavedChanges);

		_ = await history.UndoAsync();
		_ = await history.UndoAsync();

		Assert.IsFalse(history.HasUnsavedChanges);
	}

	[TestMethod]
	public async Task Eviction_OfTheStateThatTheFileHolds_LosesTheSavedPoint()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { MaxDepth = 2 });

		history.Record(new RecordingUndoEntry("a"));
		history.Record(new RecordingUndoEntry("b"));
		history.Record(new RecordingUndoEntry("c"));

		_ = await history.UndoAsync();
		_ = await history.UndoAsync();

		Assert.IsTrue(history.HasUnsavedChanges, "The state that the file opened in is gone, so undoing every entry reaches no saved state.");
	}

	[TestMethod]
	public async Task Eviction_AfterTheEntryOfTheSavedPoint_KeepsTheSavedPointReachable()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { MaxDepth = 2 });

		history.Record(new RecordingUndoEntry("a"));
		history.MarkSaved();

		history.Record(new RecordingUndoEntry("b"));
		history.Record(new RecordingUndoEntry("c"));

		Assert.AreEqual(2, history.UndoDescriptions.Count, "The entry a was evicted.");

		_ = await history.UndoAsync();
		_ = await history.UndoAsync();

		Assert.IsFalse(history.HasUnsavedChanges, "The state after a is the state below the oldest entry, so the undo of both returns to it.");
	}

	[TestMethod]
	public async Task Record_ThatClearsTheRedoListHoldingTheSavedState_LosesTheSavedPoint()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.Record(new RecordingUndoEntry("b"));

		history.MarkSaved();

		_ = await history.UndoAsync();

		Assert.IsTrue(history.HasUnsavedChanges);

		history.Record(new RecordingUndoEntry("c"));
		_ = await history.UndoAsync();

		Assert.IsTrue(history.HasUnsavedChanges, "The saved state sat on the redo list that the record cleared.");

		history.MarkSaved();

		Assert.IsFalse(history.HasUnsavedChanges);
	}

	[TestMethod]
	public void Barrier_LosesTheSavedPoint_UntilTheNextSave()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.MarkSaved();
		history.RecordBarrier("permanent delete");

		Assert.IsTrue(history.HasUnsavedChanges);

		history.MarkSaved();

		Assert.IsFalse(history.HasUnsavedChanges);
	}

	[TestMethod]
	public async Task Failure_LosesTheSavedPoint()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.MarkSaved();
		history.Record(new RecordingUndoEntry("b") { UndoFailure = new IOException("disk") });

		_ = await history.UndoAsync();

		Assert.IsTrue(history.HasUnsavedChanges);
	}

	[TestMethod]
	public async Task Obsolete_DropOfTheNewestEntry_KeepsTheStateThatTheFileHolds()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.Record(new RecordingUndoEntry("b") { UndoReadiness = UndoReadiness.Obsolete("gone") });

		history.MarkSaved();

		_ = await history.UndoAsync();

		Assert.IsFalse(history.HasUnsavedChanges, "A dropped entry changed no state.");
	}

	[TestMethod]
	public void Clear_KeepsTheStateOfTheHistory()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.MarkSaved();
		history.Clear();

		Assert.IsFalse(history.HasUnsavedChanges);

		history.Record(new RecordingUndoEntry("b"));

		Assert.IsTrue(history.HasUnsavedChanges);
	}

	[TestMethod]
	public async Task SpanningEntry_MovesTheSavedPointOfEveryHistoryItSits()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		using (tracker.BeginGroup("Rename symbol"))
		{
			a.Record(new RecordingUndoEntry("change a"));
			b.Record(new RecordingUndoEntry("change b"));
		}

		Assert.IsTrue(a.HasUnsavedChanges);
		Assert.IsTrue(b.HasUnsavedChanges);

		a.MarkSaved();

		_ = await b.UndoAsync();

		Assert.IsTrue(a.HasUnsavedChanges);
		Assert.IsFalse(b.HasUnsavedChanges, "The undo took the second history back to the state it opened in.");
	}
}
