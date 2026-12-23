namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers the rule of the three events of the tracker and the history: a handler that throws neither reaches the caller of the
/// operation, which changed its state before the event, nor keeps the later handlers from running, and its fault goes to the
/// <c>reportFault</c> of the tracker.
/// </summary>
[TestClass]
public sealed class UndoEventContainmentTests
{
	[TestMethod]
	public async Task RunCompleted_AHandlerThatThrows_DoesNotReachTheCallerAndTheLaterHandlersStillRun()
	{
		List<Exception> faults = [];
		UndoTracker tracker = new(reportFault: faults.Add);
		UndoHistory history = tracker.CreateHistory("document");
		InvalidOperationException failure = new("The handler failed.");
		int later = 0;

		tracker.RunCompleted += (_, _) => throw failure;
		tracker.RunCompleted += (_, _) => later++;

		history.Record(new RecordingUndoEntry("move"));

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.IsFalse(history.CanUndo, "The undo changed the lists before the event.");
		Assert.IsTrue(history.CanRedo);
		Assert.AreEqual(1, later);
		Assert.AreSame(failure, Assert.ContainsSingle(faults));
	}

	[TestMethod]
	public async Task RunCompleted_AHandlerThatThrowsAndNoReportFault_DropsTheFaultAndTheCallerGetsTheResult()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		tracker.RunCompleted += (_, _) => throw new InvalidOperationException("The handler failed.");

		history.Record(new RecordingUndoEntry("move"));

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
	}

	[TestMethod]
	public void ActiveHistoryChanged_AHandlerThatThrows_DoesNotReachTheSetterAndTheLaterHandlersStillRun()
	{
		List<Exception> faults = [];
		UndoTracker tracker = new(reportFault: faults.Add);
		UndoHistory history = tracker.CreateHistory("a.lua");
		InvalidOperationException failure = new("The handler failed.");
		int later = 0;

		tracker.ActiveHistoryChanged += (_, _) => throw failure;
		tracker.ActiveHistoryChanged += (_, _) => later++;

		tracker.ActiveHistory = history;

		Assert.AreSame(history, tracker.ActiveHistory, "The setter changed the active history before the event.");
		Assert.AreEqual(1, later);
		Assert.AreSame(failure, Assert.ContainsSingle(faults));
	}

	[TestMethod]
	public void ActiveHistoryChanged_AHandlerThatThrowsDuringARemoval_DoesNotReachTheCallerOfRemoveHistory()
	{
		List<Exception> faults = [];
		UndoTracker tracker = new(reportFault: faults.Add);
		UndoHistory history = tracker.CreateHistory("a.lua");

		tracker.ActiveHistory = history;
		tracker.ActiveHistoryChanged += (_, _) => throw new InvalidOperationException("The handler failed.");

		tracker.RemoveHistory("a.lua");

		Assert.IsNull(tracker.ActiveHistory);
		Assert.HasCount(1, faults);
		Assert.IsFalse(tracker.TryGetHistory("a.lua", out _));
	}

	[TestMethod]
	public void Changed_AHandlerThatThrows_DoesNotReachTheRecorderAndTheLaterHandlersStillRun()
	{
		List<Exception> faults = [];
		UndoTracker tracker = new(reportFault: faults.Add);
		UndoHistory history = tracker.CreateHistory("document");
		InvalidOperationException failure = new("The handler failed.");
		int later = 0;

		history.Changed += (_, _) => throw failure;
		history.Changed += (_, _) => later++;

		history.Record(new RecordingUndoEntry("move"));

		Assert.IsTrue(history.CanUndo, "The record changed the lists before the event.");
		Assert.AreEqual(1, later);
		Assert.AreSame(failure, Assert.ContainsSingle(faults));
	}

	[TestMethod]
	public async Task Changed_AHandlerThatThrowsDuringAnUndo_DoesNotReachTheCallerOfTheUndo()
	{
		List<Exception> faults = [];
		UndoTracker tracker = new(reportFault: faults.Add);
		UndoHistory history = tracker.CreateHistory("document");

		history.Record(new RecordingUndoEntry("move"));

		history.Changed += (_, _) => throw new InvalidOperationException("The handler failed.");

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.IsTrue(history.CanRedo);
		Assert.HasCount(1, faults);
	}

	[TestMethod]
	public void Changed_AHandlerThatThrowsAtTheEndOfAGroup_DoesNotReachTheCallerThatDisposesTheGroup()
	{
		List<Exception> faults = [];
		UndoTracker tracker = new(reportFault: faults.Add);
		UndoHistory history = tracker.CreateHistory("document");

		history.Changed += (_, _) => throw new InvalidOperationException("The handler failed.");

		using (tracker.BeginGroup("Rename"))
			history.Record(new RecordingUndoEntry("child"));

		Assert.AreEqual("Rename", history.NextUndo?.Description);
		Assert.HasCount(2, faults, "The record gave the history unsaved changes, and the commit gave it a step.");
	}

	/// <summary>
	/// The reporter is the last one to hear of a fault, so what it throws itself ends nothing that the history has begun.
	/// </summary>
	[TestMethod]
	[DataRow("handler")]
	[DataRow("merge")]
	[DataRow("size")]
	[DataRow("disposal")]
	public async Task AReporterThatThrows_KeepsNothingFromEnding(string fault)
	{
		UndoTracker tracker = new(reportFault: exception => throw new InvalidOperationException("The log is full.", exception));
		UndoHistory history = tracker.CreateHistory("document");
		FaultingEntry older = new(fault);
		int heard = 0;

		if (fault == "handler")
			history.Changed += (_, _) => throw new InvalidOperationException("The handler failed.");

		history.Changed += (_, _) => heard++;

		history.Record(older);
		history.Record(new RecordingUndoEntry("newer"));
		Assert.AreEqual(2, heard);

		Assert.AreEqual("newer | older", UndoTestHost.Show(history.UndoSteps));
		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync()).Outcome);

		history.Clear();
		Assert.IsTrue(older.IsDisposed);

		history.Record(new RecordingUndoEntry("after"));
		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync()).Outcome, "Nothing holds a place any more.");
	}

	private sealed class FaultingEntry(string fault) : IUndoEntry, IDisposable
	{
		public string Description => "older";

		public long EstimatedBytes => fault == "size" ? throw new InvalidOperationException("The size is unknown.") : 0;

		public bool IsDisposed { get; private set; }

		public ValueTask UndoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public bool TryMerge(IUndoEntry newer) => fault == "merge" ? throw new InvalidOperationException("The merge failed.") : false;

		public void Dispose()
		{
			IsDisposed = true;

			if (fault == "disposal")
				throw new InvalidOperationException("The disposal failed.");
		}
	}
}
