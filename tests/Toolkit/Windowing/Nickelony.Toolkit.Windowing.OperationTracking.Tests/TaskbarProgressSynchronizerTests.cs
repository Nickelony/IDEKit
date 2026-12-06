using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.OperationTracking;

namespace Nickelony.Toolkit.Windowing.OperationTracking.Tests;

/// <summary>
/// Verifies what the taskbar button shows for the operations that a tracker runs, and when it is asked to show it.
/// </summary>
[TestClass]
public sealed class TaskbarProgressSynchronizerTests
{
	[TestMethod]
	public void Decide_WithNoRunningOperation_ShowsNoProgress() =>
		Assert.AreEqual((TaskbarProgressState.None, 0.0), TaskbarProgressSynchronizer.Decide([]));

	[TestMethod]
	public void Decide_WhenNoOperationKnowsItsAmountOfWork_ShowsTheIndeterminateBar() =>
		Assert.AreEqual((TaskbarProgressState.Indeterminate, 0.0), TaskbarProgressSynchronizer.Decide([Running(1, null), Running(2, null)]));

	[TestMethod]
	public void Decide_ShowsTheMeanOfTheKnownFractionsAndIgnoresTheOperationsThatKnowNone() =>
		Assert.AreEqual((TaskbarProgressState.Normal, 0.4), TaskbarProgressSynchronizer.Decide([Running(1, 0.2), Running(2, null), Running(3, 0.6)]));

	[TestMethod]
	public void Show_FollowsOneOperationFromItsBeginToItsEnd()
	{
		var dispatcher = new RecordingUiDispatcher();
		var tracker = new OperationTracker(dispatcher);
		var shown = new List<(TaskbarProgressState State, double Fraction)>();

		using var synchronizer = new TaskbarProgressSynchronizer(tracker, (state, fraction) => shown.Add((state, fraction)), dispatcher);

		OperationHandle build = tracker.Begin("Build the level");

		build.Report(0.25);
		build.Report(0.75);

		build.Complete();

		Assert.AreSequenceEqual(
			[
				(TaskbarProgressState.Indeterminate, 0.0),
				(TaskbarProgressState.Normal, 0.25),
				(TaskbarProgressState.Normal, 0.75),
				(TaskbarProgressState.None, 0.0),
			],

			shown
		);
	}

	[TestMethod]
	public void Show_OfTwoOperations_ShowsTheirMeanUntilOneEnds()
	{
		var dispatcher = new RecordingUiDispatcher();
		var tracker = new OperationTracker(dispatcher);
		var shown = new List<(TaskbarProgressState State, double Fraction)>();

		using var synchronizer = new TaskbarProgressSynchronizer(tracker, (state, fraction) => shown.Add((state, fraction)), dispatcher);

		using OperationHandle import = tracker.Begin("Import the map");
		using OperationHandle build = tracker.Begin("Build the level");

		import.Report(0.2);
		build.Report(0.6);

		Assert.AreEqual((TaskbarProgressState.Normal, 0.4), shown[^1]);

		import.Complete();

		Assert.AreEqual((TaskbarProgressState.Normal, 0.6), shown[^1]);
	}

	[TestMethod]
	public void Show_OfAnOperationThatFailsOrIsCanceled_ClearsTheProgress()
	{
		var dispatcher = new RecordingUiDispatcher();
		var tracker = new OperationTracker(dispatcher);
		var shown = new List<(TaskbarProgressState State, double Fraction)>();

		using var synchronizer = new TaskbarProgressSynchronizer(tracker, (state, fraction) => shown.Add((state, fraction)), dispatcher);

		OperationHandle failing = tracker.Begin("Build the level");

		failing.Fail("The room has no floor");
		Assert.AreEqual((TaskbarProgressState.None, 0.0), shown[^1]);

		OperationHandle canceled = tracker.Begin("Import the map", isCancelable: true);

		canceled.Report(0.5);
		canceled.Cancel();
		Assert.AreEqual((TaskbarProgressState.None, 0.0), shown[^1]);
	}

	[TestMethod]
	public void Show_OfAChangeThatLeavesTheButtonAsItIs_AsksTheShellNothing()
	{
		var dispatcher = new RecordingUiDispatcher();
		var tracker = new OperationTracker(dispatcher);
		var shown = new List<(TaskbarProgressState State, double Fraction)>();

		using var synchronizer = new TaskbarProgressSynchronizer(tracker, (state, fraction) => shown.Add((state, fraction)), dispatcher);
		using OperationHandle build = tracker.Begin("Build the level");

		build.Report(0.5, "Rooms");
		build.Report(0.5, "Lights");

		Assert.AreEqual(2, shown.Count, "The indeterminate bar, then the half; the second report repeats the half.");
	}

	[TestMethod]
	public void Create_WhileAnOperationRuns_ShowsItAtOnce()
	{
		var dispatcher = new RecordingUiDispatcher();
		var tracker = new OperationTracker(dispatcher);
		var shown = new List<(TaskbarProgressState State, double Fraction)>();

		using OperationHandle build = tracker.Begin("Build the level");

		build.Report(0.5);

		using var synchronizer = new TaskbarProgressSynchronizer(tracker, (state, fraction) => shown.Add((state, fraction)), dispatcher);

		Assert.AreEqual((TaskbarProgressState.Normal, 0.5), shown.Single());
	}

	[TestMethod]
	public void Show_OfChangesThatArriveBeforeTheDispatcherRuns_SharesOneRefresh()
	{
		var dispatcher = new QueuedDispatcher();
		var tracker = new OperationTracker();
		var shown = new List<(TaskbarProgressState State, double Fraction)>();

		using var synchronizer = new TaskbarProgressSynchronizer(tracker, (state, fraction) => shown.Add((state, fraction)), dispatcher);

		dispatcher.RunQueued();

		using OperationHandle build = tracker.Begin("Build the level");

		for (int step = 1; step <= 10; step++)
			build.Report(step / 10.0);

		Assert.AreEqual(1, dispatcher.Queued, "Eleven changes queue one refresh.");
		Assert.IsEmpty(shown);

		dispatcher.RunQueued();

		Assert.AreEqual((TaskbarProgressState.Normal, 1.0), shown.Single());
	}

	[TestMethod]
	public void Dispose_ClearsTheProgressAndStopsFollowingTheTracker()
	{
		var dispatcher = new RecordingUiDispatcher();
		var tracker = new OperationTracker(dispatcher);
		var shown = new List<(TaskbarProgressState State, double Fraction)>();

		var synchronizer = new TaskbarProgressSynchronizer(tracker, (state, fraction) => shown.Add((state, fraction)), dispatcher);

		using OperationHandle build = tracker.Begin("Build the level");

		build.Report(0.5);

		synchronizer.Dispose();
		synchronizer.Dispose();

		build.Report(0.9);

		Assert.AreEqual((TaskbarProgressState.None, 0.0), shown[^1]);
		Assert.AreEqual(3, shown.Count, "The bar, the half and the clear; the report after the disposal shows nothing.");
	}

	[TestMethod]
	public void Dispose_AfterTheHandleWasDisposed_ThrowsNothing()
	{
		var dispatcher = new RecordingUiDispatcher();
		var tracker = new OperationTracker(dispatcher);

		var taskbar = TaskbarProgressHandle.Create(new NativeWindow(0, NativeWindowKind.Unknown));
		var synchronizer = new TaskbarProgressSynchronizer(tracker, taskbar, dispatcher);

		using OperationHandle build = tracker.Begin("Build the level");

		taskbar.Dispose();
		build.Report(0.5);

		synchronizer.Dispose();
	}

	[TestMethod]
	public void Create_WithAHandle_DrivesIt()
	{
		var dispatcher = new RecordingUiDispatcher();
		var tracker = new OperationTracker(dispatcher);

		using var taskbar = TaskbarProgressHandle.Create(new NativeWindow(0, NativeWindowKind.Unknown));
		using var synchronizer = new TaskbarProgressSynchronizer(tracker, taskbar, dispatcher);

		using OperationHandle build = tracker.Begin("Build the level");

		build.Report(0.5);
		build.Complete();

		Assert.IsFalse(taskbar.IsShown, "A window system with no taskbar progress shows nothing.");
	}

	[TestMethod]
	public void Create_WithoutATrackerAHandleOrADispatcher_Throws()
	{
		var dispatcher = new RecordingUiDispatcher();
		var taskbar = TaskbarProgressHandle.Create(new NativeWindow(0, NativeWindowKind.Unknown));

		Assert.ThrowsExactly<ArgumentNullException>(() => new TaskbarProgressSynchronizer(null!, taskbar, dispatcher));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new TaskbarProgressSynchronizer(new OperationTracker(), (TaskbarProgressHandle)null!, dispatcher)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => new TaskbarProgressSynchronizer(new OperationTracker(), taskbar, null!));
	}

	private static OperationSnapshot Running(long id, double? progress) =>
		new(id, Title: "Operation", State: OperationState.Running, IsCancelable: false, progress);

	private sealed class QueuedDispatcher : IUiDispatcher
	{
		private readonly Queue<Action> _queue = [];

		public int Queued => _queue.Count;

		public void RunQueued()
		{
			while (_queue.TryDequeue(out Action? callback))
				callback();
		}

		public bool CheckAccess() => true;

		public void VerifyAccess() { }

		public void Invoke(Action callback) => callback();

		public TResult Invoke<TResult>(Func<TResult> callback) => callback();

		public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default)
		{
			if (cancellationToken.IsCancellationRequested)
				return Task.FromCanceled(cancellationToken);

			callback();
			return Task.CompletedTask;
		}

		public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal) => _queue.Enqueue(callback);

		public IDisposable Schedule(TimeSpan delay, Action callback) => throw new NotSupportedException();
	}
}
