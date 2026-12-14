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
	/// <exception cref="ArgumentNullException">
	/// <paramref name="coordinator"/> or <paramref name="batch"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A deleted file has no content to reload. A <see cref="FileChangeKind.Renamed"/> entry counts as created,
	/// so its new path is queued and its old path is not, which is what a deletion of the old path and a creation
	/// of the new path queue. The store does not follow an external rename: a document stays tracked at the old path,
	/// and a host that wants it at the new path closes it and opens the new file. The coordinator ignores a blank or
	/// already queued path, and a pass skips a path the store does not track;
	/// <see cref="FileReloadCoordinator{TDecision}.PendingFileCount"/> counts what the queue holds.
	/// The call starts no pass; <see cref="StartOrJoinObservedPassAsync{TDecision}"/> queues the batch and starts
	/// or joins a pass that a dispatch need not wait for.
	/// </remarks>
	public static void QueueFileChanges<TDecision>(this FileReloadCoordinator<TDecision> coordinator, FileChangeBatch batch)
	{
		ArgumentNullException.ThrowIfNull(coordinator);
		ArgumentNullException.ThrowIfNull(batch);

		coordinator.QueueFiles(batch.Changes.Where(change => change.Kind != FileChangeKind.Deleted).Select(change => change.FilePath));
	}

	/// <summary>
	/// Queues the created and changed files of a batch as <see cref="QueueFileChanges"/> does, and starts a pass over
	/// the queue, or joins the running one, without waiting for it.
	/// </summary>
	/// <typeparam name="TDecision">The type of the host's answer to a conflict question.</typeparam>
	/// <param name="coordinator">The coordinator that reloads the files.</param>
	/// <param name="batch">The batch a watcher dispatched.</param>
	/// <param name="cancellationToken">
	/// A token that cancels the pass before its next file when this call starts it; a call that joins a running pass
	/// ignores it and completes when that pass ends.
	/// </param>
	/// <returns>
	/// The task that <see cref="FileReloadCoordinator{TDecision}.StartOrJoinObservedPassAsync"/> returns.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="coordinator"/> or <paramref name="batch"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// It is the whole dispatch of a watcher that reloads documents: the pass that it starts is observed, so its fault
	/// reaches <see cref="FileReloadHooks{TDecision}.ReportPassFaultAsync"/>, and the dispatch counts as done at once.
	/// <see cref="FileReloadCoordinator{TDecision}.StartOrJoinObservedPassAsync"/> describes the pass. A dispatch
	/// must not return the task, because it completes when the pass ends, conflict prompt included.
	/// </remarks>
	public static Task StartOrJoinObservedPassAsync<TDecision>(
		this FileReloadCoordinator<TDecision> coordinator,
		FileChangeBatch batch,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(coordinator);
		ArgumentNullException.ThrowIfNull(batch);

		coordinator.QueueFileChanges(batch);

		return coordinator.StartOrJoinObservedPassAsync(cancellationToken);
	}
}
