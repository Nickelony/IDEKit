using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.OperationTracking;

/// <summary>
/// Tracks the operations an application runs, so one surface shows the title, the progress and the cancel request
/// of each.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Begin"/> hands the running code an <see cref="OperationHandle"/> that reports progress and the end,
/// and the tracker keeps a snapshot of every running operation for a surface to read. Every begin, report and end
/// raises <see cref="OperationChanged"/> once, in the order the changes were made, so a surface that applies the events
/// in order stays in step. The tracker coalesces nothing, so a host that reports at a high rate throttles the reports
/// itself.
/// </para>
/// <para>
/// The tracker is safe to use from several threads. A subscriber that throws changes no operation, and its exception
/// goes to the fault report.
/// </para>
/// </remarks>
[SuppressMessage(
	"Design",
	"CA1001:Types that own disposable fields should be disposable",
	Justification = "The operation handles own the cancellation sources and dispose them when their operation ends; the tracker owns none."
)]
public sealed class OperationTracker
{
	private readonly Dictionary<long, OperationHandle> _running = [];
	private readonly IUiDispatcher? _dispatcher;
	private readonly Action<Exception> _reportFault;
	private readonly Queue<OperationChangedEventArgs> _pending = [];

	private long _lastId;
	private bool _isDraining;

	/// <summary>Creates a tracker with no operation running.</summary>
	/// <param name="dispatcher">
	/// The dispatcher that raises <see cref="OperationChanged"/>, or <see langword="null"/> to raise it on the
	/// reporting thread or on another thread that is already raising earlier events.
	/// </param>
	/// <param name="reportFault">
	/// Receives the exception of a subscriber or of a cancel callback that threw, or <see langword="null"/> to drop it.
	/// </param>
	public OperationTracker(IUiDispatcher? dispatcher = null, Action<Exception>? reportFault = null)
	{
		_dispatcher = dispatcher;
		_reportFault = reportFault ?? (static _ => { });
	}

	/// <summary>Raised after an operation began, reported progress or ended.</summary>
	/// <remarks>
	/// With a dispatcher, the event is posted to its thread, so a handler that touches the UI is safe.
	/// Without one, the event runs on the reporting thread or on another thread that is already raising earlier
	/// events, in change order, never nested and never twice at once. A begin, report or end from inside a subscriber
	/// is raised after the event in progress has reached every subscriber.
	/// The snapshot in the event is the operation at the moment of the change, not at the moment the handler runs.
	/// </remarks>
	public event EventHandler<OperationChangedEventArgs>? OperationChanged;

	/// <summary>Begins an operation and raises <see cref="OperationChanged"/> with its first snapshot.</summary>
	/// <param name="title">What the operation does, for a surface to show.</param>
	/// <param name="isCancelable">
	/// Whether <see cref="RequestCancel"/> can ask the operation to stop through <see cref="OperationHandle.Token"/>.
	/// </param>
	/// <returns>The handle that reports the operation and ends it.</returns>
	/// <exception cref="ArgumentException"><paramref name="title"/> is blank.</exception>
	public OperationHandle Begin(string title, bool isCancelable = false)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(title);

		OperationHandle handle;

		lock (Gate)
		{
			handle = new OperationHandle(tracker: this, id: ++_lastId, title, isCancelable);

			_running.Add(handle.Id, handle);
			Publish(handle.CaptureLocked());
		}

		Drain();

		return handle;
	}

	/// <summary>Captures the operations that are running now, in the order they began.</summary>
	/// <returns>An immutable copy that later changes do not touch.</returns>
	public IReadOnlyList<OperationSnapshot> CaptureRunning()
	{
		lock (Gate)
			return [.. _running.Values.OrderBy(handle => handle.Id).Select(handle => handle.CaptureLocked())];
	}

	/// <summary>Asks a running operation to stop by canceling its token.</summary>
	/// <param name="operationId">The <see cref="OperationSnapshot.Id"/> of the operation.</param>
	/// <returns>
	/// <see langword="true"/> when the operation runs and is cancelable; otherwise, <see langword="false"/>.
	/// The operation ends as <see cref="OperationState.Canceled"/> when the code that runs it observes the token
	/// and calls <see cref="OperationHandle.Cancel"/>.
	/// </returns>
	public bool RequestCancel(long operationId)
	{
		OperationHandle? handle;

		lock (Gate)
			_running.TryGetValue(operationId, out handle);

		return handle?.RequestCancel(_reportFault) ?? false;
	}

	/// <summary>
	/// Queues the event of a change. The caller holds the lock, so the events keep the order of the changes.
	/// </summary>
	internal void Publish(OperationSnapshot snapshot)
	{
		var args = new OperationChangedEventArgs(snapshot);

		if (_dispatcher is { } dispatcher)
			dispatcher.Post(() => Raise(args));
		else
			_pending.Enqueue(args);
	}

	/// <summary>
	/// Raises the queued events on the calling thread, in order, outside the lock; a thread that finds
	/// another one raising leaves them to it.
	/// </summary>
	internal void Drain()
	{
		lock (Gate)
		{
			if (_isDraining)
				return;

			_isDraining = true;
		}

		while (true)
		{
			OperationChangedEventArgs? next;

			lock (Gate)
			{
				if (!_pending.TryDequeue(out next))
				{
					_isDraining = false;
					return;
				}
			}

			Raise(next);
		}
	}

	internal void Forget(long operationId) => _running.Remove(operationId);

	internal object Gate { get; } = new();

	private void Raise(OperationChangedEventArgs args)
	{
		if (OperationChanged is not { } subscribers)
			return;

		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler<OperationChangedEventArgs>)subscriber;
			CallbackContainment.TryRun(() => handler(this, args), _reportFault);
		}
	}
}
