namespace Nickelony.Toolkit.FileWatching;

/// <summary>
/// Holds a recovery or a rescan back until the baseline capture of a watcher start ended, before it reads
/// the tracked snapshot.
/// </summary>
internal sealed class BaselineGate
{
	private readonly TaskCompletionSource<bool> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>
	/// Completes with <see langword="true"/> once the capture published, and with <see langword="false"/> when it ended
	/// without publishing.
	/// </summary>
	internal Task<bool> Published => _completion.Task;

	internal void Complete(bool published) => _completion.TrySetResult(published);
}
