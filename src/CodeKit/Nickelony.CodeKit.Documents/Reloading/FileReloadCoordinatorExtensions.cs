using Nickelony.Toolkit.FileWatching;

namespace Nickelony.CodeKit.Documents.Reloading;

/// <summary>Connects the batches of a file watcher to a <see cref="FileReloadCoordinator{TDecision}"/>.</summary>
public static class FileReloadCoordinatorExtensions
{
	/// <summary>
	/// Queues the created and changed files of a batch for the next reload pass, and skips the entries of kind <see cref="FileChangeKind.Deleted"/>.
	/// </summary>
	/// <typeparam name="TDecision">The type of the host's answer to a conflict question.</typeparam>
	/// <param name="coordinator">The coordinator that reloads the files.</param>
	/// <param name="batch">The batch a watcher dispatched.</param>
	/// <returns>The number of paths the call queued, before the coordinator drops a path it does not track or has queued already.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="coordinator"/> or <paramref name="batch"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A deleted file has no content to reload. The call starts no pass, so a dispatch that must not wait for a conflict prompt queues the batch
	/// here and runs <see cref="FileReloadCoordinator{TDecision}.ProcessQueuedFilesAsync"/> without awaiting it.
	/// </remarks>
	public static int QueueFileChanges<TDecision>(this FileReloadCoordinator<TDecision> coordinator, FileChangeBatch batch)
	{
		ArgumentNullException.ThrowIfNull(coordinator);
		ArgumentNullException.ThrowIfNull(batch);

		string[] paths = [.. batch.Entries.Where(change => change.Kind != FileChangeKind.Deleted).Select(change => change.FilePath)];

		coordinator.QueueFiles(paths);

		return paths.Length;
	}

	/// <summary>Queues the files of a batch and reloads every queued file, so one call takes a batch from the watcher to the documents.</summary>
	/// <typeparam name="TDecision">The type of the host's answer to a conflict question.</typeparam>
	/// <param name="coordinator">The coordinator that reloads the files.</param>
	/// <param name="batch">The batch a watcher dispatched.</param>
	/// <param name="cancellationToken">A token that can cancel the pass.</param>
	/// <returns>A task that completes when the pass that reloads the batch has ended.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="coordinator"/> or <paramref name="batch"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The task is the pass of <see cref="FileReloadCoordinator{TDecision}.ProcessQueuedFilesAsync"/>, which waits for a conflict prompt,
	/// so a watcher dispatch starts it without awaiting it.
	/// </remarks>
	public static Task ReloadFileChangesAsync<TDecision>(
		this FileReloadCoordinator<TDecision> coordinator,
		FileChangeBatch batch,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(coordinator);
		ArgumentNullException.ThrowIfNull(batch);

		coordinator.QueueFileChanges(batch);
		return coordinator.ProcessQueuedFilesAsync(cancellationToken);
	}
}
