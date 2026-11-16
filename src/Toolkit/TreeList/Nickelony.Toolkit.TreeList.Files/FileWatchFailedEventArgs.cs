namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>
/// The payload of the event that a file tree source raises after its watcher failed and was replaced.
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
}
