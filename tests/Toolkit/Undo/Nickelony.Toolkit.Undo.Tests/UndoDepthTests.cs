namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoDepthTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public void Record_BeyondTheMaxDepth_DropsTheOldestEntriesAndDisposesThem()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { MaxDepth = 3 });
		RecordingUndoEntry[] entries = [.. Enumerable.Range(0, 5).Select(index => new RecordingUndoEntry($"e{index}"))];

		foreach (RecordingUndoEntry entry in entries)
			history.Record(entry);

		Assert.AreSequenceEqual(["e4", "e3", "e2"], [.. history.UndoSteps.Select(step => step.Description)]);
		Assert.AreSequenceEqual([1, 1, 0, 0, 0], [.. entries.Select(entry => entry.DisposeCount)]);
	}

	[TestMethod]
	public void Group_CountsAsOneEntryOfTheDepth()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document", new UndoHistoryOptions { MaxDepth = 2 });

		history.Record(new RecordingUndoEntry("older"));

		using (tracker.BeginGroup("Group"))
		{
			history.Record(new RecordingUndoEntry("child 1"));
			history.Record(new RecordingUndoEntry("child 2"));
			history.Record(new RecordingUndoEntry("child 3"));
		}

		Assert.AreSequenceEqual(["Group", "older"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public void MaxDepthZero_KeepsNothingAndDisposesEveryRecordAtOnce()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { MaxDepth = 0 });
		RecordingUndoEntry entry = new("typing");
		int raised = 0;

		history.Changed += (_, _) => raised++;
		history.Record(entry);

		Assert.IsFalse(history.CanUndo);
		Assert.AreEqual(1, entry.DisposeCount);

		Assert.IsTrue(history.IsDirty, "The document has a change that the file does not have.");
		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public void MaxDepthZero_DropsTheChildrenOfAGroupThatTouchThatHistory()
	{
		UndoTracker tracker = new();

		UndoHistory off = tracker.CreateHistory("off", new UndoHistoryOptions { MaxDepth = 0 });
		UndoHistory on = tracker.CreateHistory("on");

		RecordingUndoEntry droppedChild = new("dropped");

		using (tracker.BeginGroup("Step"))
		{
			off.Record(droppedChild);
			on.Record(new RecordingUndoEntry("kept"));
		}

		Assert.AreEqual(1, droppedChild.DisposeCount);
		Assert.IsFalse(off.CanUndo);

		Assert.AreSequenceEqual(["Step"], [.. on.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public void MaxEstimatedBytes_DropsTheOldestEntriesBeyondTheBudget()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level", new UndoHistoryOptions { MaxEstimatedBytes = 100 });
		RecordingUndoEntry[] entries = [.. Enumerable.Range(0, 4).Select(index => new RecordingUndoEntry($"e{index}") { EstimatedBytes = 40 })];

		foreach (RecordingUndoEntry entry in entries)
			history.Record(entry);

		Assert.AreSequenceEqual(["e3", "e2"], [.. history.UndoSteps.Select(step => step.Description)], "Two entries of 40 bytes fit the budget of 100.");
		Assert.AreSequenceEqual([1, 1, 0, 0], [.. entries.Select(entry => entry.DisposeCount)]);
	}

	[TestMethod]
	public void MaxEstimatedBytes_KeepsTheNewestEntryEvenWhenItAloneIsLarger()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level", new UndoHistoryOptions { MaxEstimatedBytes = 100 });

		history.Record(new RecordingUndoEntry("small") { EstimatedBytes = 10 });
		history.Record(new RecordingUndoEntry("huge") { EstimatedBytes = 5_000 });

		Assert.AreSequenceEqual(["huge"], [.. history.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task MaxEstimatedBytes_KeepsTheNewestEntryWhileItIsUndone()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level", new UndoHistoryOptions { MaxEstimatedBytes = 100 });

		history.Record(new RecordingUndoEntry("huge") { EstimatedBytes = 5_000 });

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync(TestContext.CancellationToken)).Outcome);
		Assert.AreSequenceEqual(["huge"], [.. history.RedoSteps.Select(step => step.Description)]);
		Assert.AreEqual(UndoOutcome.Applied, (await history.RedoAsync(TestContext.CancellationToken)).Outcome);
	}

	[TestMethod]
	public void Options_RejectInvalidValues()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new UndoHistoryOptions { MaxDepth = -1 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new UndoHistoryOptions { MaxEstimatedBytes = 0 });
		Assert.AreEqual(100, UndoHistoryOptions.Default.MaxDepth);
		Assert.IsNull(UndoHistoryOptions.Default.MaxEstimatedBytes);
		Assert.IsNull(UndoHistoryOptions.Default.Dispatcher);
		Assert.IsNull(UndoTrackerOptions.Default.KeyComparer);
	}

	[TestMethod]
	public void Disposal_HappensWhenAnEntryIsEvicted()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { MaxDepth = 1 });
		RecordingUndoEntry evicted = new("evicted");

		history.Record(evicted);
		history.Record(new RecordingUndoEntry("newer"));

		Assert.AreEqual(1, evicted.DisposeCount);
	}

	[TestMethod]
	public void Disposal_HappensWhenABarrierClearsTheLists()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("entry");

		history.Record(entry);
		history.RecordBarrier("a permanent delete");

		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public async Task Disposal_HappensWhenARecordClearsTheRedoListThatHeldTheEntry()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("entry");

		history.Record(entry);
		_ = await history.UndoAsync();

		Assert.AreEqual(0, entry.DisposeCount, "An undone entry waits on the redo list.");

		history.Record(new RecordingUndoEntry("next"));

		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public async Task Disposal_HappensWhenAFailureDropsTheEntry()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("entry") { UndoFailure = new IOException("disk") };

		history.Record(entry);
		_ = await history.UndoAsync();

		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public async Task Disposal_HappensWhenAnObsoleteAnswerDropsTheEntry()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("entry") { UndoReadiness = UndoReadiness.Obsolete("gone") };

		history.Record(entry);
		_ = await history.UndoAsync();

		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public void Disposal_HappensWhenTheNewestEntryAbsorbsTheOneRecordedNext()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry absorbed = new("absorbed");

		history.Record(new RecordingUndoEntry("newest") { MergesWith = _ => true });
		history.Record(absorbed);

		Assert.AreEqual(1, absorbed.DisposeCount);
	}

	[TestMethod]
	public async Task Disposal_HappensWhenTheUndoOfAnEntryHasNoRedo()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("creation") { CanRedo = false };

		history.Record(entry);
		_ = await history.UndoAsync();

		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public void Disposal_HappensWhenTheHistoryIsRemoved()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		RecordingUndoEntry entry = new("entry");

		history.Record(entry);
		tracker.RemoveHistory("document");

		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public void Disposal_HappensWhenTheHistoryIsCleared_AndOnceOnly()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("entry");

		history.Record(entry);

		history.Clear();
		history.Clear();

		Assert.AreEqual(1, entry.DisposeCount);
	}

	[TestMethod]
	public void Disposal_OfAFaultingEntry_IsReportedAndDoesNotKeepTheOthersFromBeingDisposed()
	{
		List<Exception> faults = [];
		UndoTracker tracker = new(reportFault: faults.Add);
		UndoHistory history = tracker.CreateHistory("document");
		RecordingUndoEntry after = new("after");

		history.Record(new ThrowingDisposalEntry());
		history.Record(after);

		history.Clear();

		Assert.AreEqual(1, after.DisposeCount);
		Assert.HasCount(1, faults);
	}

	private sealed class ThrowingDisposalEntry : IUndoEntry, IDisposable
	{
		public string Description => "faulting";

		public ValueTask UndoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public void Dispose() => throw new InvalidOperationException("The disposal failed.");
	}
}
