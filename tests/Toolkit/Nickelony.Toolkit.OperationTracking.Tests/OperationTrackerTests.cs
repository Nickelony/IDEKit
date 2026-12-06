namespace Nickelony.Toolkit.OperationTracking.Tests;

/// <summary>
/// Covers the tracker and the handle: the snapshot, the reports, the cancel request, the end of an operation
/// and the change event.
/// </summary>
[TestClass]
public sealed class OperationTrackerTests
{
	[TestMethod]
	public void TwoOperations_ReportProgressAndOneIsCanceled_EachChangeReachesTheDispatcher()
	{
		var dispatcher = new RecordingUiDispatcher();
		var tracker = new OperationTracker(dispatcher);

		List<OperationSnapshot> changes = [];

		tracker.OperationChanged += (object? _, OperationChangedEventArgs e) => changes.Add(e.Operation);

		using OperationHandle import = tracker.Begin("Import the map", isCancelable: true);
		using OperationHandle build = tracker.Begin("Build the level");

		import.Report(0.25, "Reading rooms");
		build.Report(null, "Starting");

		Assert.IsTrue(tracker.RequestCancel(import.Id));
		Assert.IsTrue(import.Token.IsCancellationRequested);

		import.Cancel();
		build.Complete();

		Assert.AreEqual(changes.Count, dispatcher.PostCount, "Every change is posted to the dispatcher.");

		Assert.AreSequenceEqual(
			[
				(import.Id, OperationState.Running, (double?)null),
				(build.Id, OperationState.Running, (double?)null),
				(import.Id, OperationState.Running, 0.25),
				(build.Id, OperationState.Running, null),
				(import.Id, OperationState.Canceled, 0.25),
				(build.Id, OperationState.Completed, 1),
			],

			[.. changes.Select(change => (change.Id, change.State, change.Fraction))]
		);

		Assert.AreEqual("Reading rooms", changes[4].Message);
		Assert.IsEmpty(tracker.CaptureRunning());
	}

	[TestMethod]
	public void CaptureRunning_ListsTheRunningOperationsInTheOrderTheyBegan()
	{
		var tracker = new OperationTracker();

		using OperationHandle first = tracker.Begin("First");
		using OperationHandle second = tracker.Begin("Second", isCancelable: true);

		first.Report(0.5);
		first.Complete();

		IReadOnlyList<OperationSnapshot> running = tracker.CaptureRunning();

		Assert.HasCount(1, running);
		Assert.AreEqual(new OperationSnapshot(Id: second.Id, Title: "Second", State: OperationState.Running, IsCancelable: true), running[0]);
	}

	[TestMethod]
	public void RequestCancel_OfAnOperationThatIsNotCancelable_ReturnsFalseAndLeavesItRunning()
	{
		var tracker = new OperationTracker();
		using OperationHandle handle = tracker.Begin("Save");

		Assert.IsFalse(tracker.RequestCancel(handle.Id));
		Assert.IsFalse(handle.Token.CanBeCanceled);
		Assert.HasCount(1, tracker.CaptureRunning());
	}

	[TestMethod]
	public void RequestCancel_OfAnUnknownOrEndedOperation_ReturnsFalse()
	{
		var tracker = new OperationTracker();
		using OperationHandle handle = tracker.Begin("Save", isCancelable: true);
		handle.Complete();

		Assert.IsFalse(tracker.RequestCancel(handle.Id));
		Assert.IsFalse(tracker.RequestCancel(999));
	}

	[TestMethod]
	public void RequestCancel_KeepsTheOperationRunningUntilItsCodeEndsIt()
	{
		var tracker = new OperationTracker();
		using OperationHandle handle = tracker.Begin("Export", isCancelable: true);

		tracker.RequestCancel(handle.Id);

		Assert.AreEqual(OperationState.Running, tracker.CaptureRunning()[0].State);
	}

	[TestMethod]
	public void Fail_EndsTheOperationWithItsMessage_AndALaterEndChangesNothing()
	{
		var tracker = new OperationTracker();
		List<OperationSnapshot> changes = [];
		tracker.OperationChanged += (object? _, OperationChangedEventArgs e) => changes.Add(e.Operation);

		OperationHandle handle = tracker.Begin("Compile");
		handle.Fail("The compiler crashed.");
		handle.Complete();
		handle.Report(0.9);
		handle.Dispose();

		Assert.HasCount(2, changes);
		Assert.AreEqual(OperationState.Failed, changes[1].State);
		Assert.AreEqual("The compiler crashed.", changes[1].Message);
	}

	[TestMethod]
	public void Report_ClampsTheFractionIntoTheRange()
	{
		var tracker = new OperationTracker();
		using OperationHandle handle = tracker.Begin("Copy");

		handle.Report(7);
		Assert.AreEqual(1, tracker.CaptureRunning()[0].Fraction);

		handle.Report(-3);
		Assert.AreEqual(0, tracker.CaptureRunning()[0].Fraction);

		handle.Report(double.NaN);
		Assert.IsNull(tracker.CaptureRunning()[0].Fraction);
	}

	[TestMethod]
	public void Dispose_OfARunningOperation_EndsItAsFailedOrAsCanceledWhenCancelWasRequested()
	{
		var tracker = new OperationTracker();
		List<OperationState> ends = [];
		tracker.OperationChanged += (object? _, OperationChangedEventArgs e) => ends.Add(e.Operation.State);

		tracker.Begin("Thrown").Dispose();

		OperationHandle asked = tracker.Begin("Asked", isCancelable: true);
		tracker.RequestCancel(asked.Id);
		asked.Dispose();

		Assert.AreSequenceEqual([OperationState.Running, OperationState.Failed, OperationState.Running, OperationState.Canceled], ends);
		Assert.IsEmpty(tracker.CaptureRunning());
	}

	[TestMethod]
	public void OperationChanged_WithoutADispatcher_RaisesInOrderOnTheReportingThread_AndASubscriberThatThrowsIsReported()
	{
		List<Exception> faults = [];

		var tracker = new OperationTracker(reportFault: faults.Add);

		List<int> threads = [];
		List<double?> seen = [];

		tracker.OperationChanged += (object? _, OperationChangedEventArgs _) => throw new InvalidOperationException("A bad subscriber.");

		tracker.OperationChanged += (object? _, OperationChangedEventArgs e) =>
		{
			threads.Add(Environment.CurrentManagedThreadId);
			seen.Add(e.Operation.Fraction);
		};

		using OperationHandle handle = tracker.Begin("Order");

		handle.Report(0.1);
		handle.Report(0.2);

		Assert.AreSequenceEqual([null, 0.1, 0.2], seen);
		Assert.IsTrue(threads.All(thread => thread == Environment.CurrentManagedThreadId));
		Assert.HasCount(3, faults);
	}

	[TestMethod]
	public void Begin_WithABlankTitle_Throws() => Assert.ThrowsExactly<ArgumentException>(() => new OperationTracker().Begin(" "));

	[TestMethod]
	public void CancelCallbackThatThrows_IsReportedAndTheRequestStillSucceeds()
	{
		List<Exception> faults = [];
		var tracker = new OperationTracker(reportFault: faults.Add);
		using OperationHandle handle = tracker.Begin("Stubborn", isCancelable: true);

		handle.Token.Register(() => throw new InvalidOperationException("A bad callback."));

		Assert.IsTrue(tracker.RequestCancel(handle.Id));
		Assert.IsTrue(handle.Token.IsCancellationRequested);
		Assert.HasCount(1, faults);
	}

	[TestMethod]
	public void OperationChanged_WithoutADispatcher_RaisesAChangeMadeInASubscriberAfterTheEventInProgressReachedEverySubscriber()
	{
		var tracker = new OperationTracker();

		List<string> log = [];

		OperationHandle? nested = null;

		tracker.OperationChanged += (object? _, OperationChangedEventArgs e) =>
		{
			log.Add($"first {e.Operation.Title}");

			if (e.Operation.Title == "Outer")
				nested = tracker.Begin("Nested");

			log.Add($"first returned {e.Operation.Title}");
		};

		tracker.OperationChanged += (object? _, OperationChangedEventArgs e) => log.Add($"second {e.Operation.Title}");

		using OperationHandle outer = tracker.Begin("Outer");

		Assert.AreSequenceEqual(
			["first Outer", "first returned Outer", "second Outer", "first Nested", "first returned Nested", "second Nested"],
			log
		);

		nested?.Dispose();
	}

	[TestMethod]
	public async Task OperationChanged_WithoutADispatcher_LeavesAChangeToTheThreadThatIsAlreadyRaising()
	{
		var tracker = new OperationTracker();

		int reportingThread = Environment.CurrentManagedThreadId;

		using ManualResetEventSlim inSubscriber = new();
		using ManualResetEventSlim release = new();

		List<(string Title, int Thread)> seen = [];

		tracker.OperationChanged += (object? _, OperationChangedEventArgs e) =>
		{
			lock (seen)
				seen.Add((e.Operation.Title, Environment.CurrentManagedThreadId));

			if (e.Operation.Title == "Held")
			{
				inSubscriber.Set();
				release.Wait();
			}
		};

		Task<OperationHandle> holder = Task.Run(() => tracker.Begin("Held"));

		Assert.IsTrue(inSubscriber.Wait(TimeSpan.FromSeconds(15)));

		using OperationHandle other = tracker.Begin("Other");

		lock (seen)
			Assert.HasCount(1, seen, "The reporting thread returns at once and leaves the event to the thread that is raising.");

		release.Set();

		using OperationHandle held = await holder;

		Assert.AreSequenceEqual(["Held", "Other"], seen.Select(entry => entry.Title));
		Assert.AreEqual(seen[0].Thread, seen[1].Thread);
		Assert.AreNotEqual(reportingThread, seen[1].Thread);
	}
}
