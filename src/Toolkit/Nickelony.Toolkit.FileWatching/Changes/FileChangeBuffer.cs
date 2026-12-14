namespace Nickelony.Toolkit.FileWatching;

/// <summary>
/// Holds the file-change coalescers a buffering owner drains together: one holds changes pending the next dispatch,
/// and one holds drained changes that must be replayed before newer pending changes.
/// </summary>
/// <param name="pathComparison">
/// The comparison that decides which paths coalesce into one change,
/// or <see langword="null"/> for the current platform's.
/// </param>
/// <remarks>
/// <para>
/// The debouncer and the buffering owners share this type, so the ordering rule
/// lives here once. The replayed changes drain first, so a batch that failed a dispatch attempt keeps its order ahead
/// of the changes buffered during that attempt. Draining both coalescers into one batch keeps a re-buffered delete
/// and a newer create of one path in order, so both are forwarded instead of canceling each other out.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// Each coalescer is safe for concurrent callers, so <see cref="AddPending"/> and <see cref="AddPendingRange"/> may run
/// on any thread, even during a drain, and a change lands in the batch being drained or in the next one.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="DrainBatch"/> is not atomic across the two coalescers, so the replayed-first order holds
/// only when <see cref="AddReplayed"/> and <see cref="AddReplayedRange"/> do not run during it.
/// </description>
/// </item>
/// <item>
/// <description>
/// Concurrent drains take disjoint changes and give no order across their batches, so an owner that needs one ordered
/// stream serializes the drains and the replayed additions itself.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class FileChangeBuffer(LocalPathComparisonPolicy? pathComparison = null)
{
	private readonly FileChangeCoalescer _pendingChanges = new(pathComparison);

	private readonly FileChangeCoalescer _replayedChanges = new(pathComparison);

	/// <summary>Whether no change is buffered.</summary>
	public bool IsEmpty => _pendingChanges.IsEmpty && _replayedChanges.IsEmpty;

	/// <summary>
	/// The number of buffered entries, one per path in each coalescer, so a path held both pending and replayed
	/// counts twice.
	/// </summary>
	/// <remarks>
	/// A path whose delete and create are both kept counts once, although draining yields two changes for it.
	/// </remarks>
	public int Count => _pendingChanges.Count + _replayedChanges.Count;

	/// <summary>Adds or merges one pending change.</summary>
	/// <param name="filePath">The normalized file path.</param>
	/// <param name="kind">
	/// The change kind, which is not <see cref="FileChangeKind.Renamed"/>: a rename names its old path,
	/// so <see cref="AddPendingRange"/> takes it as a <see cref="FileChange"/>.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="filePath"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="kind"/> is <see cref="FileChangeKind.Renamed"/>.</exception>
	public void AddPending(string filePath, FileChangeKind kind)
	{
		ArgumentNullException.ThrowIfNull(filePath);

		if (kind == FileChangeKind.Renamed)
			throw new ArgumentException("A renamed change names its old path, so add it as a FileChange through AddPendingRange.", nameof(kind));

		_pendingChanges.Add(filePath, kind);
	}

	/// <summary>Adds or merges the rename of one file into the pending changes.</summary>
	/// <param name="oldFilePath">The normalized path the file had.</param>
	/// <param name="newFilePath">The normalized path the file has now.</param>
	internal void AddPendingRename(string oldFilePath, string newFilePath) => _pendingChanges.AddRename(oldFilePath, newFilePath);

	/// <summary>Adds or merges a sequence of pending changes.</summary>
	/// <param name="changes">The changes to merge.</param>
	/// <exception cref="ArgumentNullException"><paramref name="changes"/> is <see langword="null"/>.</exception>
	public void AddPendingRange(IReadOnlyList<FileChange> changes)
	{
		ArgumentNullException.ThrowIfNull(changes);
		_pendingChanges.AddRange(changes);
	}

	/// <summary>Requeues a drained batch into the replay buffer, preserving its drained order.</summary>
	/// <param name="batch">The batch to requeue.</param>
	/// <exception cref="ArgumentNullException"><paramref name="batch"/> is <see langword="null"/>.</exception>
	public void AddReplayed(FileChangeBatch batch)
	{
		ArgumentNullException.ThrowIfNull(batch);
		_replayedChanges.AddRange(batch.Changes, isReplay: true);
	}

	/// <summary>Adds or merges a sequence of changes into the replay buffer.</summary>
	/// <param name="changes">The changes to merge.</param>
	/// <exception cref="ArgumentNullException"><paramref name="changes"/> is <see langword="null"/>.</exception>
	public void AddReplayedRange(IReadOnlyList<FileChange> changes)
	{
		ArgumentNullException.ThrowIfNull(changes);
		_replayedChanges.AddRange(changes, isReplay: true);
	}

	/// <summary>Drains the coalescers into the next batch, replayed changes first.</summary>
	/// <returns>
	/// The changes buffered when the drain ran, in dispatch order; a change added during the drain lands in this batch
	/// or stays for the next one.
	/// </returns>
	public FileChangeBatch DrainBatch()
	{
		if (_replayedChanges.IsEmpty)
			return _pendingChanges.DrainBatch();

		FileChangeBatch replayedBatch = _replayedChanges.DrainBatch();

		if (_pendingChanges.IsEmpty)
			return replayedBatch;

		FileChangeBatch pendingBatch = _pendingChanges.DrainBatch();

		var combinedChanges = new List<FileChange>(replayedBatch.Count + pendingBatch.Count);

		combinedChanges.AddRange(replayedBatch.Changes);
		combinedChanges.AddRange(pendingBatch.Changes);

		return new FileChangeBatch(combinedChanges);
	}
}
