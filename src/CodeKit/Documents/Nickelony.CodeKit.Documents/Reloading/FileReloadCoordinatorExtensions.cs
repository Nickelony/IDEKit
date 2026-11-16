using Nickelony.Toolkit.FileWatching;

namespace Nickelony.CodeKit.Documents.Reloading;

/// <summary>Connects the batches of a file watcher to a <see cref="FileReloadCoordinator{TDecision}"/>.</summary>
public static class FileReloadCoordinatorExtensions
{
	/// <summary>
	/// Queues the created and changed files of a batch for the next reload pass, and skips the entries
	/// of kind <see cref="FileChangeKind.Deleted"/>.
	/// </summary>
	/// <typeparam name="TDecision">The type of the host's answer to a conflict question.</typeparam>
	/// <param name="coordinator">The coordinator that reloads the files.</param>
	/// <param name="batch">The batch a watcher dispatched.</param>
	/// <returns>
	/// The number of created and changed paths in the batch. The coordinator ignores a blank or already queued path,
	/// and a pass skips a path the store does not track.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="coordinator"/> or <paramref name="batch"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A deleted file has no content to reload.
	/// The call starts no pass, so a dispatch that must not wait for a conflict prompt queues the batch here and runs
	/// <see cref="FileReloadCoordinator{TDecision}.ProcessQueuedFilesAsync"/> without awaiting it.
	/// </remarks>
	public static int QueueFileChanges<TDecision>(this FileReloadCoordinator<TDecision> coordinator, FileChangeBatch batch)
	{
		ArgumentNullException.ThrowIfNull(coordinator);
		ArgumentNullException.ThrowIfNull(batch);

		string[] paths = [.. batch.Entries.Where(change => change.Kind != FileChangeKind.Deleted).Select(change => change.FilePath)];

		coordinator.QueueFiles(paths);

		return paths.Length;
	}
}
