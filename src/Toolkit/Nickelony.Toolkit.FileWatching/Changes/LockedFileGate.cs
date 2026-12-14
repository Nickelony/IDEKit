namespace Nickelony.Toolkit.FileWatching;

/// <summary>
/// Holds back the changes of files that another program still holds open, until the file opens for reading or the wait
/// runs out.
/// </summary>
/// <remarks>
/// <para>
/// Each drained batch is split by path. A deleted entry and a file that opens are ready, a file that is locked
/// and has waited less than the maximum wait is held, and a file that stayed locked for the whole wait is expired,
/// which the delivered batch carries in <see cref="FileChangeBatch.Changes"/> and names in
/// <see cref="FileChangeBatch.LockedChanges"/>. The wait of a path starts at the first probe that finds it locked, and a
/// change that arrives meanwhile does not restart it. A locked change that a later deletion of the same path follows is
/// dropped, because the deletion decides the file.
/// </para>
/// <para>
/// The gate is not thread safe: the dispatcher calls it under its dispatch gate, so one split runs at a time.
/// </para>
/// </remarks>
internal sealed class LockedFileGate
{
	private enum LockedFileOutcome
	{
		Ready,
		Held,
		Expired,
	}

	private readonly TimeSpan _maxWait;
	private readonly LocalPathComparisonPolicy _pathComparison;
	private readonly TimeProvider _timeProvider;
	private readonly Func<string, bool> _isLocked;

	// The timestamp of the first probe that found each path locked, until the path opens, expires or is deleted.
	private readonly Dictionary<string, long> _lockedSince;

	/// <param name="maxWait">How long a locked file is held back before it expires.</param>
	/// <param name="pathComparison">
	/// The comparison that decides which paths are one file, or <see langword="null"/> for the current platform's.
	/// </param>
	/// <param name="timeProvider">
	/// The clock that times the wait, or <see langword="null"/> for the system clock.
	/// </param>
	/// <param name="isLocked">
	/// Tells whether a file is locked, or <see langword="null"/> for <see cref="FileLockProbe.IsLocked(string)"/>.
	/// </param>
	internal LockedFileGate(
		TimeSpan maxWait,
		LocalPathComparisonPolicy? pathComparison = null,
		TimeProvider? timeProvider = null,
		Func<string, bool>? isLocked = null
	)
	{
		_maxWait = maxWait;
		_pathComparison = pathComparison ?? LocalPathComparisonPolicy.ForCurrentPlatform;
		_timeProvider = timeProvider ?? TimeProvider.System;
		_isLocked = isLocked ?? FileLockProbe.IsLocked;
		_lockedSince = new Dictionary<string, long>(_pathComparison.Comparer);
	}

	/// <summary>Splits a drained batch into the changes to deliver now and the changes to hold back.</summary>
	/// <param name="drained">The drained batch.</param>
	/// <returns>
	/// The batch to deliver, which holds the changes that are ready and the changes whose file stayed locked until the
	/// wait ran out, with the latter named in <see cref="FileChangeBatch.LockedChanges"/>, and the batch of changes to try
	/// again later.
	/// </returns>
	internal (FileChangeBatch Ready, FileChangeBatch Held) Split(FileChangeBatch drained)
	{
		long now = _timeProvider.GetTimestamp();

		var outcomes = new Dictionary<string, LockedFileOutcome>(_pathComparison.Comparer);

		List<FileChange> changes = SplitUnreadyRenames(drained.Changes, outcomes, now);
		Dictionary<string, int> lastDeletions = FindLastDeletions(changes);

		var delivered = new List<FileChange>();
		var held = new List<FileChange>();
		var expired = new List<FileChange>();

		for (int i = 0; i < changes.Count; i++)
		{
			FileChange change = changes[i];

			if (change.Kind == FileChangeKind.Deleted)
			{
				_lockedSince.Remove(change.FilePath);
				outcomes.Remove(change.FilePath);

				delivered.Add(change);

				continue;
			}

			// A path that appears twice in one batch is probed once, so both changes reach the same list.
			if (!outcomes.TryGetValue(change.FilePath, out LockedFileOutcome outcome))
			{
				outcome = Judge(change.FilePath, now);
				outcomes[change.FilePath] = outcome;
			}

			if (outcome == LockedFileOutcome.Ready)
			{
				delivered.Add(change);
				continue;
			}

			// A deletion that follows the change of a path decides the file, so the change is neither held nor reported as locked.
			if (lastDeletions.TryGetValue(change.FilePath, out int deletedAt) && deletedAt > i)
				continue;

			if (outcome == LockedFileOutcome.Held)
			{
				held.Add(change);
				continue;
			}

			// A change whose wait ran out is delivered with the others, in the order of the batch, and named as locked.
			delivered.Add(change);
			expired.Add(change);
		}

		return (new FileChangeBatch(delivered, expired), new FileChangeBatch(held));
	}

	/// <summary>
	/// Replaces each renamed change whose file cannot be delivered yet with the deletion of its old path
	/// and the creation of its new path, so the gate never holds a rename.
	/// </summary>
	/// <remarks>
	/// A rename is not held because it moves no content: a held rename would let a later change
	/// of its old path overtake it, or lose the old path when a deletion of the new path follows. A rename is split
	/// when its new file is locked or its old path was held before, and the creation of the new path then waits
	/// as it does without renames. A rename that names no old path counts as a creation, and a file that moved away
	/// takes no wait of its old path along.
	/// </remarks>
	private List<FileChange> SplitUnreadyRenames(IReadOnlyList<FileChange> changes, Dictionary<string, LockedFileOutcome> outcomes, long now)
	{
		var result = new List<FileChange>(changes.Count);

		foreach (FileChange change in changes)
		{
			if (change.Kind != FileChangeKind.Renamed)
			{
				result.Add(change);
				continue;
			}

			if (change.OldFilePath is not string oldPath)
			{
				result.Add(new FileChange(change.FilePath, FileChangeKind.Created));
				continue;
			}

			if (!outcomes.TryGetValue(change.FilePath, out LockedFileOutcome outcome))
			{
				outcome = Judge(change.FilePath, now);
				outcomes[change.FilePath] = outcome;
			}

			bool isUnready = outcome != LockedFileOutcome.Ready || _lockedSince.ContainsKey(oldPath);

			_ = _lockedSince.Remove(oldPath);

			if (!isUnready)
			{
				result.Add(change);
				continue;
			}

			result.Add(new FileChange(oldPath, FileChangeKind.Deleted));
			result.Add(new FileChange(change.FilePath, FileChangeKind.Created));
		}

		return result;
	}

	private Dictionary<string, int> FindLastDeletions(IReadOnlyList<FileChange> changes)
	{
		var lastDeletions = new Dictionary<string, int>(_pathComparison.Comparer);

		for (int i = 0; i < changes.Count; i++)
		{
			if (changes[i].Kind == FileChangeKind.Deleted)
				lastDeletions[changes[i].FilePath] = i;
		}

		return lastDeletions;
	}

	private LockedFileOutcome Judge(string filePath, long now)
	{
		if (!_isLocked(filePath))
		{
			_lockedSince.Remove(filePath);
			return LockedFileOutcome.Ready;
		}

		if (!_lockedSince.TryGetValue(filePath, out long since))
		{
			_lockedSince[filePath] = now;
			return LockedFileOutcome.Held;
		}

		if (_timeProvider.GetElapsedTime(since, now) < _maxWait)
			return LockedFileOutcome.Held;

		_lockedSince.Remove(filePath);

		return LockedFileOutcome.Expired;
	}
}
