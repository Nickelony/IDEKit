using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.OperationTracking;

namespace Nickelony.Toolkit.Windowing.OperationTracking;

/// <summary>Shows the progress of the running operations of a tracker on the taskbar button of a window.</summary>
/// <remarks>
/// <para>
/// The button shows the mean progress of the running operations that report a fraction,
/// and the indeterminate bar while operations run and none reports one. It shows no progress while no operation runs.
/// A failed or canceled operation is not running, so it leaves no mark; a host that wants one sets the state
/// of the <see cref="TaskbarProgressHandle"/> itself.
/// </para>
/// <para>
/// Every change of the tracker queues one refresh on the dispatcher, and changes that arrive
/// before it runs share it, so the button follows the operations without a call for each report. Create and dispose
/// the synchronizer on the user interface thread, because the shell's taskbar list is single-threaded.
/// Disposing it stops the mirroring and clears the progress it showed.
/// </para>
/// <para>
/// The caller keeps the ownership of the <see cref="TaskbarProgressHandle"/> and disposes it after the synchronizer;
/// disposing the synchronizer never disposes the handle.
/// </para>
/// </remarks>
public sealed class TaskbarProgressSynchronizer : IDisposable
{
	private readonly OperationTracker _tracker;
	private readonly Action<TaskbarProgressState, double> _show;
	private readonly IUiDispatcher _dispatcher;

	private int _isRefreshQueued;
	private int _isDisposed;

	private (TaskbarProgressState State, double Fraction) _shown = (TaskbarProgressState.None, 0);

	/// <summary>Starts to mirror the running operations of a tracker, and shows the ones that run now.</summary>
	/// <param name="tracker">The tracker whose running operations the button shows.</param>
	/// <param name="taskbar">
	/// The progress of the taskbar button, which the synchronizer drives until it is disposed. The caller keeps the
	/// ownership of the handle and disposes it after the synchronizer; <see cref="Dispose"/> never disposes it.
	/// </param>
	/// <param name="dispatcher">The dispatcher of the user interface, which every update of the button runs on.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="tracker"/>, <paramref name="taskbar"/> or <paramref name="dispatcher"/>
	/// is <see langword="null"/>.
	/// </exception>
	public TaskbarProgressSynchronizer(OperationTracker tracker, TaskbarProgressHandle taskbar, IUiDispatcher dispatcher)
	{
		ArgumentNullException.ThrowIfNull(tracker);
		ArgumentNullException.ThrowIfNull(taskbar);
		ArgumentNullException.ThrowIfNull(dispatcher);

		_tracker = tracker;
		_show = taskbar.Set;
		_dispatcher = dispatcher;

		Start();
	}

	internal TaskbarProgressSynchronizer(OperationTracker tracker, Action<TaskbarProgressState, double> show, IUiDispatcher dispatcher)
	{
		_tracker = tracker;
		_show = show;
		_dispatcher = dispatcher;

		Start();
	}

	/// <summary>Stops mirroring the tracker and clears the progress that the button shows.</summary>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
			return;

		_tracker.OperationChanged -= HandleOperationChanged;
		Show(TaskbarProgressState.None, 0);
	}

	/// <summary>
	/// Decides what the button shows for the operations that run: the mean of the known fractions,
	/// or an indeterminate bar.
	/// </summary>
	internal static (TaskbarProgressState State, double Fraction) Decide(IReadOnlyList<OperationSnapshot> running)
	{
		if (running.Count == 0)
			return (TaskbarProgressState.None, 0);

		double[] known =
		[
			.. running.Select(operation => operation.Fraction).Where(progress => progress.HasValue).Select(progress => progress.GetValueOrDefault()),
		];

		return known.Length == 0 ? (TaskbarProgressState.Indeterminate, 0) : (TaskbarProgressState.Normal, known.Average());
	}

	private void Start()
	{
		_tracker.OperationChanged += HandleOperationChanged;
		QueueRefresh();
	}

	private void HandleOperationChanged(object? sender, OperationChangedEventArgs e) => QueueRefresh();

	private void QueueRefresh()
	{
		if (Interlocked.Exchange(ref _isRefreshQueued, 1) != 0)
			return;

		_dispatcher.Post(Refresh);
	}

	private void Refresh()
	{
		Volatile.Write(ref _isRefreshQueued, 0);

		if (Volatile.Read(ref _isDisposed) != 0)
			return;

		(TaskbarProgressState state, double fraction) = Decide(_tracker.CaptureRunning());

		Show(state, fraction);
	}

	// A call that repeats what the button shows is skipped, and a handle that its host disposed first has nothing left to show.
	private void Show(TaskbarProgressState state, double fraction)
	{
		if (_shown == (state, fraction))
			return;

		_shown = (state, fraction);

		try
		{
			_show(state, fraction);
		}
		catch (ObjectDisposedException)
		{
			// The host disposed the handle before the synchronizer, so the progress is already gone.
		}
	}
}
