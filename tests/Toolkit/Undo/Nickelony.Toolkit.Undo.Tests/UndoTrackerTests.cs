namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoTrackerTests
{
	[TestMethod]
	public void CreateHistory_UnderAKeyInUse_Throws()
	{
		UndoTracker tracker = new();

		_ = tracker.CreateHistory("a.lua");

		Assert.ThrowsExactly<ArgumentException>(() => tracker.CreateHistory("a.lua"));
	}

	[TestMethod]
	public void GetOrCreateHistory_FindsTheHistoryItCreated()
	{
		UndoTracker tracker = new();

		UndoHistory created = tracker.GetOrCreateHistory("a.lua");

		Assert.AreSame(created, tracker.GetOrCreateHistory("a.lua"));
		Assert.IsTrue(tracker.TryGetHistory("a.lua", out UndoHistory? found));
		Assert.AreSame(created, found);
		Assert.IsFalse(tracker.TryGetHistory("b.lua", out UndoHistory? missing));
		Assert.IsNull(missing);
	}

	[TestMethod]
	public void KeyComparer_MakesTwoSpellingsOfOneKeyOneHistory()
	{
		UndoTracker tracker = new(new UndoTrackerOptions { KeyComparer = new CaseInsensitiveKeyComparer() });

		UndoHistory first = tracker.CreateHistory("C:\\Project\\Main.lua");

		Assert.AreSame(first, tracker.GetOrCreateHistory("c:\\project\\MAIN.lua"));
		Assert.ThrowsExactly<ArgumentException>(() => tracker.CreateHistory("C:\\PROJECT\\main.lua"));
	}

	[TestMethod]
	public void Rekey_MovesTheHistoryToTheNewKey()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("old.lua");

		history.Record(new RecordingUndoEntry("typing"));

		tracker.Rekey("old.lua", "new.lua");

		Assert.AreEqual("new.lua", history.Key);
		Assert.IsFalse(tracker.TryGetHistory("old.lua", out _));
		Assert.IsTrue(tracker.TryGetHistory("new.lua", out UndoHistory? found));
		Assert.AreSame(history, found);
		Assert.IsTrue(found.CanUndo, "The history keeps its entries across the rename.");
	}

	[TestMethod]
	public void Rekey_ToAnotherSpellingOfItsOwnKey_KeepsTheHistory()
	{
		UndoTracker tracker = new(new UndoTrackerOptions { KeyComparer = new CaseInsensitiveKeyComparer() });
		UndoHistory history = tracker.CreateHistory("main.lua");

		tracker.Rekey("main.lua", "Main.lua");

		Assert.AreEqual("Main.lua", history.Key);
		Assert.AreSame(history, tracker.GetOrCreateHistory("MAIN.LUA"));
	}

	[TestMethod]
	public void Rekey_OntoAKeyInUse_Throws()
	{
		UndoTracker tracker = new();

		_ = tracker.CreateHistory("a.lua");
		_ = tracker.CreateHistory("b.lua");

		Assert.ThrowsExactly<ArgumentException>(() => tracker.Rekey("a.lua", "b.lua"));
		Assert.ThrowsExactly<ArgumentException>(() => tracker.Rekey("missing.lua", "c.lua"));
	}

	[TestMethod]
	public void RemoveHistory_DisposesItsEntriesAndFreesTheKey()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("a.lua");
		RecordingUndoEntry entry = new("typing");

		history.Record(entry);
		tracker.RemoveHistory("a.lua");

		Assert.AreEqual(1, entry.DisposeCount);
		Assert.IsFalse(tracker.TryGetHistory("a.lua", out _));
		Assert.IsFalse(history.CanUndo);

		history.Record(new RecordingUndoEntry("late"));

		Assert.IsFalse(history.CanUndo, "A removed history keeps nothing.");

		tracker.RemoveHistory("a.lua");

		Assert.AreNotSame(history, tracker.CreateHistory("a.lua"));
	}

	[TestMethod]
	public async Task TryRemoveEmptyHistory_KeepsAHistoryThatHoldsAStepOrAChangeInProgress()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("a.lua");
		UndoHistory other = tracker.CreateHistory("b.lua");

		using (tracker.BeginGroup("Rename"))
		{
			history.Record(new RecordingUndoEntry("here"));
			other.Record(new RecordingUndoEntry("there"));

			Assert.IsFalse(tracker.TryRemoveEmptyHistory("a.lua"), "The group holds a change of it.");
		}

		Assert.IsFalse(tracker.TryRemoveEmptyHistory("a.lua"), "It has a step to undo.");

		_ = await other.UndoAsync();

		Assert.IsFalse(tracker.TryRemoveEmptyHistory("a.lua"), "It has a step to redo.");

		history.Clear();

		using (history.BlockUndo("The import runs."))
			Assert.IsTrue(tracker.TryRemoveEmptyHistory("a.lua"));

		Assert.IsFalse(tracker.TryGetHistory("a.lua", out _));
		Assert.IsTrue(tracker.TryRemoveEmptyHistory("a.lua"), "There is none any more.");
	}

	[TestMethod]
	public void TryRemoveEmptyHistory_KeepsAHistoryUntilItsSaveEnded()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("a.lua");

		Assert.IsTrue(history.TryBeginSave("Save", out UndoSaveHandle? save, out _));
		Assert.IsFalse(tracker.TryRemoveEmptyHistory("a.lua"), "The host reads the document.");

		save.EndReading();
		Assert.IsFalse(tracker.TryRemoveEmptyHistory("a.lua"), "The host writes the file.");

		save.Dispose();
		Assert.IsTrue(history.IsDirty);
		Assert.IsTrue(tracker.TryRemoveEmptyHistory("a.lua"));
	}

	[TestMethod]
	public void ActiveHistory_RaisesAChangeAndIsClearedWhenTheHistoryIsRemoved()
	{
		UndoTracker tracker = new();

		UndoHistory first = tracker.CreateHistory("a.lua");
		UndoHistory second = tracker.CreateHistory("b.lua");

		int raised = 0;

		tracker.ActiveHistoryChanged += (_, _) => raised++;

		Assert.IsNull(tracker.ActiveHistory);

		tracker.ActiveHistory = first;
		tracker.ActiveHistory = first;
		tracker.ActiveHistory = second;

		Assert.AreEqual(2, raised);
		Assert.AreSame(second, tracker.ActiveHistory);

		tracker.RemoveHistory("b.lua");

		Assert.IsNull(tracker.ActiveHistory);
		Assert.AreEqual(3, raised);
	}

	[TestMethod]
	public void ActiveHistory_RejectsAHistoryOfAnotherTracker()
	{
		UndoTracker tracker = new();
		UndoHistory foreign = new UndoTracker().CreateHistory("other");

		Assert.ThrowsExactly<ArgumentException>(() => tracker.ActiveHistory = foreign);
	}

	[TestMethod]
	public void Clear_ForgetsEveryEntryOfEveryHistory()
	{
		UndoTracker tracker = new();

		UndoHistory a = tracker.CreateHistory("a.lua");
		UndoHistory b = tracker.CreateHistory("b.lua");

		a.Record(new RecordingUndoEntry("a"));

		using (tracker.BeginGroup("Both"))
		{
			a.Record(new RecordingUndoEntry("a child"));
			b.Record(new RecordingUndoEntry("b child"));
		}

		tracker.Clear();

		Assert.IsFalse(a.CanUndo);
		Assert.IsFalse(b.CanUndo);
	}

	[TestMethod]
	public void CreateHistory_RejectsANullKey()
	{
		UndoTracker tracker = new();

		Assert.ThrowsExactly<ArgumentNullException>(() => tracker.CreateHistory(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => tracker.TryGetHistory(null!, out _));
	}

	[TestMethod]
	public void ActiveHistory_StaysWhenAnotherHistoryIsRemoved_AndCanBeCleared()
	{
		UndoTracker tracker = new();
		UndoHistory active = tracker.CreateHistory("a.lua");
		UndoHistory removed = tracker.CreateHistory("b.lua");

		tracker.ActiveHistory = active;

		int raised = 0;
		tracker.ActiveHistoryChanged += (_, _) => raised++;

		tracker.RemoveHistory("b.lua");

		Assert.AreSame(active, tracker.ActiveHistory);
		Assert.AreEqual(0, raised);
		Assert.ThrowsExactly<ArgumentException>(() => tracker.ActiveHistory = removed);

		tracker.ActiveHistory = null;
		Assert.IsNull(tracker.ActiveHistory);
	}

	private sealed class CaseInsensitiveKeyComparer : IEqualityComparer<object>
	{
		public new bool Equals(object? x, object? y) => string.Equals(x as string, y as string, StringComparison.OrdinalIgnoreCase);
		public int GetHashCode(object obj) => StringComparer.OrdinalIgnoreCase.GetHashCode((string)obj);
	}
}
