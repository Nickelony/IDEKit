namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>
/// The payload of the event that a file tree source raises after its watcher failed and the source tried to replace it.
/// </summary>
public sealed class FileWatchFailedEventArgs : EventArgs
{
	/// <summary>Creates the payload.</summary>
	/// <param name="error">Why the watcher failed.</param>
	/// <exception cref="ArgumentNullException"><paramref name="error"/> is <see langword="null"/>.</exception>
	public FileWatchFailedEventArgs(Exception error)
	{
		ArgumentNullException.ThrowIfNull(error);
		Error = error;
	}

	/// <summary>Why the watcher failed.</summary>
	public Exception Error { get; }

	/// <summary>
	/// How the start of the replacement watcher ended, or <see langword="null"/> when the source tried no restart because
	/// the budget of restarts ran out; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// <see cref="FileWatcherStartOutcome.Started"/> and <see cref="FileWatcherStartOutcome.AlreadyRunning"/> mean a watcher
	/// runs again. Another outcome means the restart did not take, and <see langword="null"/> means the source stopped
	/// restarting a watcher that keeps failing. The tree then has no live updates until a host calls
	/// <see cref="FileTreeSource.StartWatching"/> again.
	/// </remarks>
	public FileWatcherStartOutcome? RestartOutcome { get; init; }
}
