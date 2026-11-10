namespace Nickelony.Toolkit.FileWatching;

/// <summary>One watcher start in progress, with the failure its watcher reported before the start settled.</summary>
/// <remarks>
/// The failure fields are guarded by the supervisor lock.
/// </remarks>
internal sealed class PendingWatcherStart
{
	internal TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	internal IFileWatcher? FailedWatcher { get; set; }

	internal Exception? Failure { get; set; }
}
