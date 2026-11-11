namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class UndoHistoryTests
{
	[TestMethod]
	public async Task UndoAsync_RevertsTheNewestEntryAndRedoDoesItAgain()
	{
		UndoHistory history = new();

		RecordingUndoEntry first = new("first");
		RecordingUndoEntry second = new("second");

		history.Record(first);
		history.Record(second);

		UndoResult undo = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, undo.Outcome);
		Assert.AreEqual("second", undo.Label);

		CollectionAssert.AreEqual(new[] { "undo second" }, second.Calls);

		Assert.AreEqual("first", history.NextUndoLabel);
		Assert.AreEqual("second", history.NextRedoLabel);

		UndoResult redo = await history.RedoAsync();

		Assert.AreEqual(UndoOutcome.Applied, redo.Outcome);
		CollectionAssert.AreEqual(new[] { "undo second", "redo second" }, second.Calls);
		Assert.AreEqual("second", history.NextUndoLabel);
	}

	[TestMethod]
	public async Task Record_AfterAnUndo_ClearsTheRedoList()
	{
		UndoHistory history = new();
		history.Record(new RecordingUndoEntry("a"));
		_ = await history.UndoAsync();

		history.Record(new RecordingUndoEntry("b"));

		Assert.AreEqual(0, history.RedoCount);
	}

	[TestMethod]
	public async Task UndoAsync_OfAnEmptyHistory_DoesNothing()
	{
		UndoHistory history = new();

		Assert.AreEqual(UndoOutcome.NothingToApply, (await history.UndoAsync()).Outcome);
		Assert.AreEqual(UndoOutcome.NothingToApply, (await history.RedoAsync()).Outcome);
		Assert.IsFalse(history.CanUndo(out string? reason));
		Assert.AreEqual("Nothing to undo.", reason);
	}

	[TestMethod]
	public void Record_BeyondTheMaxDepth_DropsTheOldestEntries()
	{
		UndoHistory history = new(maxDepth: 3);

		for (int index = 0; index < 5; index++)
			history.Record(new RecordingUndoEntry($"e{index}"));

		Assert.AreEqual(3, history.UndoCount);
		Assert.AreEqual("e4", history.NextUndoLabel);
	}

	[TestMethod]
	public async Task UndoAsync_OfAnEntryThatRefuses_DropsItWithTheReason()
	{
		UndoHistory history = new();

		history.Record(new RecordingUndoEntry("a"));
		history.Record(new RecordingUndoEntry("b") { Refusal = "The file changed." });

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("The file changed.", result.Message);
		Assert.AreEqual("a", history.NextUndoLabel);
		Assert.AreEqual(0, history.RedoCount);
	}

	[TestMethod]
	public void CanUndo_ReportsTheReasonOfTheNewestEntry()
	{
		UndoHistory history = new();
		history.Record(new RecordingUndoEntry("a") { Refusal = "Busy." });

		Assert.IsFalse(history.CanUndo(out string? reason));
		Assert.AreEqual("Busy.", reason);
	}

	[TestMethod]
	public async Task UndoAsync_OfAnEntryThatThrows_DropsItAndReportsAFailure()
	{
		UndoHistory history = new();
		history.Record(new RecordingUndoEntry("a") { Failure = new IOException("gone") });

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.AreEqual("gone", result.Message);
		Assert.AreEqual(0, history.UndoCount);
	}

	[TestMethod]
	public async Task UndoAsync_Canceled_KeepsTheEntry()
	{
		UndoHistory history = new();
		history.Record(new RecordingUndoEntry("a") { Failure = new OperationCanceledException() });
		using CancellationTokenSource source = new();
		await source.CancelAsync();

		UndoResult result = await history.UndoAsync(source.Token);

		Assert.AreEqual(UndoOutcome.Canceled, result.Outcome);
		Assert.AreEqual(1, history.UndoCount);
	}

	[TestMethod]
	public void RecordBarrier_EmptiesBothLists()
	{
		UndoHistory history = new();

		history.Record(new RecordingUndoEntry("a"));
		history.Record(new RecordingUndoEntry("b"));

		history.RecordBarrier();

		Assert.AreEqual(0, history.UndoCount);
		Assert.AreEqual(0, history.RedoCount);
	}

	[TestMethod]
	public void Changed_IsRaisedByEveryChangeOfTheLists()
	{
		UndoHistory history = new();
		int raised = 0;

		history.Changed += (_, _) => raised++;

		history.Record(new RecordingUndoEntry("a"));
		history.Clear();

		Assert.AreEqual(2, raised);
	}

	[TestMethod]
	public void TheConstructor_RejectsANonPositiveDepth() => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new UndoHistory(0));
}
