namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoHistoryTests
{
	[TestMethod]
	public async Task UndoAsync_RevertsTheNewestEntryAndRedoDoesItAgain()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		List<string> log = [];

		history.Record(new RecordingUndoEntry("first", log));
		history.Record(new RecordingUndoEntry("second", log));

		UndoResult undo = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.AreEqual("second", undo.Description);
		Assert.AreEqual("first", history.NextUndo?.Description);
		Assert.AreEqual("second", history.NextRedo?.Description);

		UndoResult redo = await history.RedoAsync();

		Assert.AreEqual(UndoOutcome.Applied, redo.Outcome);
		Assert.AreEqual("second", history.NextUndo?.Description);
		Assert.IsFalse(history.CanRedo);
		Assert.AreSequenceEqual(["check-undo second", "undo second", "check-redo second", "redo second"], log);
	}

	[TestMethod]
	public async Task UndoAsync_OfAnEmptyHistory_ReportsNothingToApply()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		UndoResult undo = await history.UndoAsync();
		UndoResult redo = await history.RedoAsync();

		Assert.AreEqual(UndoOutcome.NothingToApply, undo.Outcome);
		Assert.AreEqual("Nothing to undo.", undo.Message);
		Assert.AreEqual(UndoOutcome.NothingToApply, redo.Outcome);
		Assert.AreEqual("Nothing to redo.", redo.Message);
		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task Record_AfterAnUndo_ClearsAndDisposesTheRedoList()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry undone = new("undone");

		history.Record(undone);
		_ = await history.UndoAsync();

		Assert.IsTrue(history.CanRedo);

		history.Record(new RecordingUndoEntry("next"));

		Assert.IsFalse(history.CanRedo);
		Assert.AreEqual(1, undone.DisposeCount);
	}

	[TestMethod]
	public void Descriptions_ListTheNewestEntryFirst()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.Record(new RecordingUndoEntry("b"));
		history.Record(new RecordingUndoEntry("c"));

		Assert.AreSequenceEqual(["c", "b", "a"], [.. history.UndoSteps.Select(step => step.Description)]);
		Assert.IsEmpty(history.RedoSteps.Select(step => step.Description));
	}

	[TestMethod]
	public async Task Descriptions_OfTheRedoList_ListTheLastUndoneEntryFirst()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		history.Record(new RecordingUndoEntry("a"));
		history.Record(new RecordingUndoEntry("b"));

		_ = await history.UndoAsync();
		_ = await history.UndoAsync();

		Assert.AreSequenceEqual(["a", "b"], [.. history.RedoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task Clear_DisposesTheEntryThatARunWouldReachLastFirst()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		List<string> log = [];

		foreach (string description in new[] { "1", "2", "3", "4" })
			history.Record(new RecordingUndoEntry(description, log));

		_ = await history.UndoAsync();
		_ = await history.UndoAsync();
		log.Clear();

		history.Clear();

		Assert.AreSequenceEqual(["dispose 4", "dispose 3", "dispose 1", "dispose 2"], log);
	}

	[TestMethod]
	public async Task Changed_IsRaisedByEveryChangeOfTheLists()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		int raised = 0;

		history.Changed += (_, _) => raised++;

		history.Record(new RecordingUndoEntry("a"));
		Assert.AreEqual(1, raised);

		_ = await history.UndoAsync();
		Assert.AreEqual(2, raised);

		// The history was clean, so it also tells that it is dirty while the entry works.
		_ = await history.RedoAsync();
		Assert.AreEqual(4, raised);

		history.RecordBarrier("a delete");
		Assert.AreEqual(5, raised);

		history.Clear();
		Assert.AreEqual(6, raised);
	}

	[TestMethod]
	public async Task UndoAsync_OfAnEntryWithNoRedo_DropsItAndEmptiesTheRedoList()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		RecordingUndoEntry creation = new("create", log: null) { CanRedo = false };
		RecordingUndoEntry later = new("later");

		history.Record(creation);
		history.Record(later);

		_ = await history.UndoAsync();

		Assert.IsTrue(history.CanRedo);

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.IsFalse(history.CanRedo);
		Assert.IsFalse(history.CanUndo);
		Assert.AreEqual(1, creation.DisposeCount);
		Assert.AreEqual(1, later.DisposeCount);
	}

	[TestMethod]
	public async Task UndoAsync_AfterTheEntryWasUndone_TheSameObjectRunsAgain()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		List<string> log = [];

		history.Record(new RecordingUndoEntry("a", log));

		for (int round = 0; round < 3; round++)
		{
			Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync()).Outcome);
			Assert.AreEqual(UndoOutcome.Applied, (await history.RedoAsync()).Outcome);
		}

		Assert.AreEqual(3, log.Count(line => line == "undo a"));
		Assert.AreEqual(3, log.Count(line => line == "redo a"));
	}

	[TestMethod]
	public void Record_RejectsANullEntry()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		Assert.ThrowsExactly<ArgumentNullException>(() => history.Record(null!));
	}

	[TestMethod]
	public void RecordBarrier_RejectsAnEmptyDescription()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		Assert.ThrowsExactly<ArgumentException>(() => history.RecordBarrier(" "));
	}
}
