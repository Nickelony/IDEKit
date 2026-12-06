namespace Nickelony.Toolkit.FileWatching;

/// <summary>
/// The owner callbacks that a <see cref="FileWatchSupervisor"/> consults, reports to and dispatches through.
/// </summary>
/// <remarks>
/// The owner supplies
/// every callback but <see cref="ObserveBackgroundTask"/>, and the <see cref="FileWatchSupervisor"/> constructor
/// rejects a missing one. <see cref="IsEnabled"/> and <see cref="IsDisposed"/> run under the supervisor's lock,
/// so they must return without blocking; <see cref="ReportFailure"/> and <see cref="ObserveBackgroundTask"/>
/// can run inside the watcher's failure callback, so they must return promptly. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/FileWatchingGuide.md#the-supervisor">file-watching guide</see>
/// lists the rules. A callback added later is an optional init-only property,
/// never a <see langword="required"/> one, so an initializer compiled against these hooks still builds.
/// </remarks>
public sealed class FileWatchSupervisorHooks
{
	/// <summary>Reports whether the owner currently wants watching, which gates every watcher start.</summary>
	public required Func<bool> IsEnabled { get; init; }

	/// <summary>Reports whether the owner is disposed, which stops every start, recovery and reconciliation.</summary>
	public required Func<bool> IsDisposed { get; init; }

	/// <summary>
	/// Reports a failure that the supervisor could not recover from, once until a watcher starts again or the failure
	/// code changes.
	/// </summary>
	public required Action<FileWatchFailure> ReportFailure { get; init; }

	/// <summary>
	/// Forwards coalesced file changes of the supervisor's root to the owner, naming the delivering supervisor
	/// so a nested root's own watcher stays the single forwarder for its subtree.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The hook runs on a thread-pool thread and never under the supervisor lock. The supervisor calls it one batch at a time:
	/// a batch of the current watcher, a batch of a failed watcher that is still draining, a recovery replay and a rescan
	/// wait for each other, so the hook never runs twice at once for one supervisor.
	/// </para>
	/// <para>
	/// A hook must not await <see cref="FileWatchSupervisor.RescanAsync"/> of the supervisor it is called for, because the
	/// rescan would wait for the hook that awaits it.
	/// </para>
	/// </remarks>
	public required Func<FileWatchSupervisor, FileChangeBatch, CancellationToken, Task> DispatchAsync { get; init; }

	/// <summary>
	/// Observes a background task of the supervisor, such as the reconciliation after a watcher recovery,
	/// and the description of it.
	/// </summary>
	/// <remarks>
	/// When this is <see langword="null"/>, the supervisor logs the fault of the task
	/// as a warning to its own logger. An owner that wants another level, a count of the pending tasks or a status
	/// line supplies it, and <see cref="TaskFaultObserver"/> reports the fault of a task nobody awaits.
	/// </remarks>
	public Action<Task, string>? ObserveBackgroundTask { get; init; }
}
