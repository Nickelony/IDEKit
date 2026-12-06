namespace Nickelony.Toolkit.FileWatching;

/// <summary>Describes the outcome of attempting to start a file watcher.</summary>
/// <remarks>
/// The enum can grow as a start learns another way to end, so a host that switches over it keeps a default branch.
/// </remarks>
public enum FileWatcherStartOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The watcher started watching on this call.</summary>
	Started = 1,

	/// <summary>The watcher was already watching, so this call made no change.</summary>
	AlreadyRunning = 2,

	/// <summary>The watcher could not start because it was already disposed.</summary>
	Disposed = 3,

	/// <summary>The watcher could not start because the root folder could not be found or is unavailable.</summary>
	RootUnavailable = 4,

	/// <summary>
	/// The watcher failed to start because root folder validation, watcher creation, or activation threw,
	/// or because a watcher error during activation stopped it.
	/// </summary>
	Failed = 5,
}

/// <summary>
/// Reports the outcome of attempting to start a file watcher together with the exception that caused a failed start.
/// </summary>
/// <param name="Outcome">The watcher start outcome.</param>
/// <param name="Exception">
/// The exception reported by a failed start, or <see langword="null"/> when a failed start has none, such as a watcher
/// error the owner already received during activation.
/// </param>
/// <remarks>
/// Only <see cref="FileWatcherStartOutcome.Failed"/> carries an exception;
/// <see cref="FileWatcherStartOutcome.Started"/> and <see cref="FileWatcherStartOutcome.AlreadyRunning"/> count
/// as a started watcher (see <see cref="Succeeded"/>).
/// </remarks>
public readonly record struct FileWatcherStartResult(FileWatcherStartOutcome Outcome, Exception? Exception)
{
	/// <summary>
	/// Whether the watcher is running after the start attempt, either because it started
	/// now or because it was already running.
	/// </summary>
	public bool Succeeded => Outcome is FileWatcherStartOutcome.Started or FileWatcherStartOutcome.AlreadyRunning;
}
