using System.Collections.Concurrent;

namespace Nickelony.Toolkit.FileWatching;

/// <summary>Coalesces repeated file change updates per path into one pending change.</summary>
/// <param name="pathComparison">
/// The comparison that decides which paths coalesce into one change,
/// or <see langword="null"/> for the current platform's.
/// </param>
/// <remarks>
/// <para>
/// Coalescing keeps the first pending occurrence order of each path, preserves delete/create replacement semantics,
/// and keeps the path casing of each preserved occurrence. <see cref="FileChangeBuffer"/> pairs two coalescers
/// for the buffering owners, such as <see cref="FileChangeDebouncer"/>.
/// </para>
/// <para>
/// Draining returns the coalesced changes in first-pending order and clears the coalescer. The coalescer is safe
/// for concurrent callers: every change to its entries runs under one lock, because a rename touches the entries
/// of two paths.
/// </para>
/// <para>
/// A rename that <see cref="AddRename"/> takes joins the entries of its two paths, and the pending entries
/// decide what the rename becomes. A pending entry is either known to the host (the file existed before the window)
/// or fresh (the window created it), and the result keeps that difference:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A rename of a file the host knows becomes <see cref="FileChangeKind.Renamed"/>,
/// with a <see cref="FileChangeKind.Changed"/> after it when the file changed in the window. A rename of a file
/// the window created becomes a creation of the new path.
/// </description>
/// </item>
/// <item>
/// <description>
/// A rename of a renamed file moves its start: the chain A to B and B to C is one rename from A to C, and a rename
/// back to the start is a change of the start, because the host may have read the start while the file was away.
/// </description>
/// </item>
/// <item>
/// <description>
/// A rename onto a path the host knows replaces that file: the old path is deleted and the new path changed.
/// A deletion of a renamed file deletes the path it came from.
/// </description>
/// </item>
/// <item>
/// <description>
/// A state that no rule above covers, such as a rename that only changes letter case, is added as the deletion
/// of the old path and the creation of the new path, which is what the coalescer does without renames.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class FileChangeCoalescer(LocalPathComparisonPolicy? pathComparison = null)
{
	private readonly ConcurrentDictionary<string, CoalescedFileChange> _changes = new(
		(pathComparison ?? LocalPathComparisonPolicy.ForCurrentPlatform).Comparer
	);

	// Every write to _changes holds it: a rename reads and writes the entries of two paths as one step. The lock-free
	// reads of IsEmpty and Count stay valid because the dictionary is concurrent.
	private readonly object _syncRoot = new();

	private long _nextSequence;

	/// <summary>
	/// Stores the coalesced change kind, the order in which the path first became pending, and the path casing
	/// of each occurrence that still contributes to the coalesced change.
	/// </summary>
	/// <param name="Sequence">The first pending occurrence order for the path.</param>
	/// <param name="PrimaryPath">
	/// The path casing of the most recent occurrence that still contributes to the primary change kind
	/// (a later occurrence can refresh the casing without replacing the kind).
	/// </param>
	/// <param name="PrimaryKind">The first effective coalesced change kind.</param>
	/// <param name="SecondaryPath">The path casing of the occurrence that owns the secondary change kind.</param>
	/// <param name="SecondaryKind">
	/// The second effective coalesced change kind when a delete/create pair must be preserved, or the change
	/// of a renamed file.
	/// </param>
	/// <param name="PrimaryOldPath">
	/// The path the renamed file came
	/// from when <paramref name="PrimaryKind"/> is <see cref="FileChangeKind.Renamed"/>; otherwise, <see langword="null"/>.
	/// </param>
	private readonly record struct CoalescedFileChange(
		long Sequence,
		string PrimaryPath,
		FileChangeKind PrimaryKind,
		string? SecondaryPath = null,
		FileChangeKind? SecondaryKind = null,
		string? PrimaryOldPath = null
	);

	internal bool IsEmpty => _changes.IsEmpty;

	internal int Count => _changes.Count;

	/// <summary>
	/// Adds a change, or merges it into any buffered change for the same path,
	/// preserving delete/create replacement semantics.
	/// </summary>
	/// <param name="filePath">
	/// The normalized file path. Changes with an empty or whitespace-only path are ignored.
	/// </param>
	/// <param name="kind">
	/// The incoming change kind. An undefined kind is stored only when no change is buffered for the path.
	/// A <see cref="FileChangeKind.Renamed"/> kind that names no old path is a creation of <paramref name="filePath"/>.
	/// </param>
	internal void Add(string filePath, FileChangeKind kind)
	{
		if (string.IsNullOrWhiteSpace(filePath))
			return;

		lock (_syncRoot)
			AddCore(filePath, kind == FileChangeKind.Renamed ? FileChangeKind.Created : kind);
	}

	/// <summary>Adds a change, taking the rename of <see cref="FileChange.OldFilePath"/> as a rename.</summary>
	/// <param name="change">The change to add.</param>
	/// <param name="isReplay">
	/// Whether the change comes from a batch that was already drained, which the rename rules treat with more care.
	/// </param>
	internal void Add(FileChange change, bool isReplay = false)
	{
		if (change.Kind == FileChangeKind.Renamed && !string.IsNullOrWhiteSpace(change.OldFilePath))
			AddRename(change.OldFilePath, change.FilePath, isReplay);
		else
			Add(change.FilePath, change.Kind);
	}

	/// <summary>
	/// Adds the rename of a file, joining it with the buffered changes of both paths as the type remarks describe.
	/// </summary>
	/// <param name="oldFilePath">The normalized path the file had.</param>
	/// <param name="newFilePath">The normalized path the file has now.</param>
	/// <param name="isReplay">
	/// Whether the rename comes from a batch that was already drained: a rename back to the start is then no proof
	/// that nothing changed, so it is added as a delete and a create instead of canceling out.
	/// </param>
	/// <remarks>
	/// A blank path leaves the other path to the plain add: a blank old path is a creation, and a blank new path
	/// is a deletion.
	/// </remarks>
	internal void AddRename(string oldFilePath, string newFilePath, bool isReplay = false)
	{
		if (string.IsNullOrWhiteSpace(oldFilePath))
		{
			Add(newFilePath, FileChangeKind.Created);
			return;
		}

		if (string.IsNullOrWhiteSpace(newFilePath))
		{
			Add(oldFilePath, FileChangeKind.Deleted);
			return;
		}

		lock (_syncRoot)
		{
			if (!TryAddRename(oldFilePath, newFilePath, isReplay))
				AddAsDeleteAndCreate(oldFilePath, newFilePath);
		}
	}

	/// <summary>Adds or merges a sequence of file changes into the coalescer.</summary>
	/// <param name="changes">The changes to merge.</param>
	/// <param name="isReplay">Whether the changes come from a batch that was already drained.</param>
	internal void AddRange(IReadOnlyList<FileChange> changes, bool isReplay = false)
	{
		for (int i = 0; i < changes.Count; i++)
			Add(changes[i], isReplay);
	}

	/// <summary>Adds one change under the lock; the caller holds <see cref="_syncRoot"/>.</summary>
	private void AddCore(string filePath, FileChangeKind kind)
	{
		long newSequence = Interlocked.Increment(ref _nextSequence);

		if (!_changes.TryGetValue(filePath, out CoalescedFileChange existingChange))
		{
			_changes[filePath] = new CoalescedFileChange(newSequence, filePath, kind);
			return;
		}

		if (existingChange.PrimaryKind == FileChangeKind.Renamed)
		{
			AddToRenamed(existingChange, filePath, kind);
			return;
		}

		if (TryCombine(existing: existingChange, incomingPath: filePath, incoming: kind, combined: out CoalescedFileChange combinedChange))
			_changes[filePath] = combinedChange;
		else
			_ = _changes.TryRemove(filePath, out _);
	}

	private void AddAsDeleteAndCreate(string oldFilePath, string newFilePath)
	{
		AddCore(oldFilePath, FileChangeKind.Deleted);
		AddCore(newFilePath, FileChangeKind.Created);
	}

	/// <summary>Where the content that a rename moves came from, as far as the buffered changes tell.</summary>
	/// <param name="Path">The path the host knew the file by.</param>
	/// <param name="IsFresh">Whether the window created the file, so the host knows no path for it.</param>
	/// <param name="IsChanged">Whether the file changed in the window.</param>
	private readonly record struct RenameState(string Path, bool IsFresh, bool IsChanged);

	/// <summary>
	/// Joins a rename with the buffered changes of its two paths; the caller holds <see cref="_syncRoot"/>.
	/// </summary>
	/// <returns>
	/// <see langword="false"/> when the buffered changes are in a state that no rename rule covers,
	/// and nothing changed.
	/// </returns>
	private bool TryAddRename(string oldFilePath, string newFilePath, bool isReplay)
	{
		// Both names are one key when the comparison ignores case, which makes the rename the case-only replacement
		// that the delete and create rules already keep observable.
		if (_changes.Comparer.Equals(oldFilePath, newFilePath))
			return false;

		bool hasSource = _changes.TryGetValue(oldFilePath, out CoalescedFileChange source);
		bool hasTarget = _changes.TryGetValue(newFilePath, out CoalescedFileChange target);

		// A native watcher per scope can report the same rename twice, and the second report adds nothing.
		if (!hasSource && hasTarget && target.PrimaryKind == FileChangeKind.Renamed && _changes.Comparer.Equals(target.PrimaryOldPath, oldFilePath))
			return true;

		if (!TryReadOrigin(hasEntry: hasSource, entry: source, oldFilePath, out RenameState origin))
			return false;

		if (!TryReadTarget(hasEntry: hasTarget, entry: target, isKnown: out bool targetIsKnown, out string? replacedOrigin))
			return false;

		bool isChain = hasSource && source.PrimaryKind == FileChangeKind.Renamed;

		if (!origin.IsFresh && _changes.Comparer.Equals(origin.Path, newFilePath))
		{
			// The file is back where the host knows it, but the host can have read the start while the file was away, so the
			// start is reported as changed and a host that reads it again finds the file. A batch that was drained already
			// is added as a delete and a create, which the dispatcher folds into the same change.
			if (hasTarget || isReplay)
				return false;

			_ = _changes.TryRemove(oldFilePath, out _);

			AddCore(newFilePath, FileChangeKind.Changed);

			return true;
		}

		// A chain that ends on a path that another pending rename vacates (a swap, a rotation, a rename back over a moved
		// name) has no order in which a host could apply it from front to back.
		if (isChain && VacatesPathOfAnotherRename(oldFilePath, newFilePath))
			return false;

		_ = _changes.TryRemove(oldFilePath, out _);
		_ = _changes.TryRemove(newFilePath, out _);

		// A file the host knows is gone once another file takes its path, so its old path is deleted before the new
		// path is reported.
		if (targetIsKnown && !origin.IsFresh)
			AddEarlierDelete(origin.Path);

		if (replacedOrigin is not null)
			AddEarlierDelete(replacedOrigin);

		long sequence = Interlocked.Increment(ref _nextSequence);

		// The folded rename keeps the place of the first rename of its chain, so the entries that the chain left behind
		// on its start path, such as a file created there since, still follow the rename.
		long renameSequence = isChain ? source.Sequence : sequence;

		_changes[newFilePath] = (targetIsKnown, origin) switch
		{
			(true, _) => new CoalescedFileChange(sequence, newFilePath, FileChangeKind.Changed),
			(_, { IsFresh: true }) => new CoalescedFileChange(sequence, newFilePath, FileChangeKind.Created),

			(_, { IsChanged: true }) => new CoalescedFileChange(
				Sequence: renameSequence,
				PrimaryPath: newFilePath,
				PrimaryKind: FileChangeKind.Renamed,
				SecondaryPath: newFilePath,
				SecondaryKind: FileChangeKind.Changed,
				PrimaryOldPath: origin.Path
			),

			_ => new CoalescedFileChange(
				Sequence: renameSequence,
				PrimaryPath: newFilePath,
				PrimaryKind: FileChangeKind.Renamed,
				PrimaryOldPath: origin.Path
			),
		};

		return true;
	}

	/// <summary>
	/// Reports whether a buffered rename, other than the one at the source path, moves a file away from a path.
	/// </summary>
	private bool VacatesPathOfAnotherRename(string sourcePath, string path)
	{
		foreach (KeyValuePair<string, CoalescedFileChange> entry in _changes)
		{
			if (
				entry.Value.PrimaryKind == FileChangeKind.Renamed
				&& !_changes.Comparer.Equals(entry.Key, sourcePath)
				&& _changes.Comparer.Equals(entry.Value.PrimaryOldPath, path)
			)
			{
				return true;
			}
		}

		return false;
	}

	private static bool TryReadOrigin(bool hasEntry, CoalescedFileChange entry, string oldFilePath, out RenameState origin)
	{
		origin = new RenameState(oldFilePath, IsFresh: false, IsChanged: false);

		if (!hasEntry)
			return true;

		switch (entry.PrimaryKind, entry.SecondaryKind)
		{
			case (FileChangeKind.Created, null):
				origin = origin with { IsFresh = true };
				return true;

			case (FileChangeKind.Changed, null):
			case (FileChangeKind.Deleted, FileChangeKind.Created):
				origin = origin with { IsChanged = true };
				return true;

			case (FileChangeKind.Renamed, null):
			case (FileChangeKind.Renamed, FileChangeKind.Changed):
				origin = new RenameState(entry.PrimaryOldPath ?? oldFilePath, IsFresh: false, entry.SecondaryKind is not null);
				return true;

			default:
				return false;
		}
	}

	private static bool TryReadTarget(bool hasEntry, CoalescedFileChange entry, out bool isKnown, out string? replacedOrigin)
	{
		isKnown = false;
		replacedOrigin = null;

		if (!hasEntry)
			return true;

		switch (entry.PrimaryKind, entry.SecondaryKind)
		{
			case (FileChangeKind.Created, null):
				return true;

			case (FileChangeKind.Changed, null):
			case (FileChangeKind.Deleted, null):
			case (FileChangeKind.Deleted, FileChangeKind.Created):
				isKnown = true;
				return true;

			case (FileChangeKind.Renamed, null):
			case (FileChangeKind.Renamed, FileChangeKind.Changed):
				replacedOrigin = entry.PrimaryOldPath;
				return true;

			default:
				return false;
		}
	}

	/// <summary>
	/// Adds the deletion of a file that the host knows and that went away before the buffered changes of its path.
	/// </summary>
	/// <param name="path">The path the host knows the file by.</param>
	/// <remarks>
	/// The deletion comes first because the buffered changes of the path happened after the file moved away, so a file
	/// that was created there since replaces it instead of canceling the deletion.
	/// </remarks>
	private void AddEarlierDelete(string path)
	{
		long sequence = Interlocked.Increment(ref _nextSequence);

		if (!_changes.TryGetValue(path, out CoalescedFileChange existing))
		{
			_changes[path] = new CoalescedFileChange(sequence, path, FileChangeKind.Deleted);
			return;
		}

		switch (existing.PrimaryKind, existing.SecondaryKind)
		{
			case (FileChangeKind.Created, null):
			case (FileChangeKind.Changed, null):
				// A file that exists again under the vacated name replaces the one that moved away.
				_changes[path] = existing with
				{
					PrimaryPath = path,
					PrimaryKind = FileChangeKind.Deleted,
					SecondaryPath = existing.PrimaryPath,
					SecondaryKind = FileChangeKind.Created,
				};

				break;

			case (FileChangeKind.Renamed, _):
				// Another file was renamed onto the path that the host knew, which replaced it and deleted the file
				// that moved.
				_changes[path] = new CoalescedFileChange(existing.Sequence, existing.PrimaryPath, FileChangeKind.Changed);

				if (existing.PrimaryOldPath is not null)
					AddEarlierDelete(existing.PrimaryOldPath);

				break;
		}
	}

	/// <summary>Adds a change to the entry of a renamed file; the caller holds <see cref="_syncRoot"/>.</summary>
	private void AddToRenamed(CoalescedFileChange existing, string filePath, FileChangeKind incoming)
	{
		if (incoming != FileChangeKind.Deleted)
		{
			// A write after the rename leaves the rename and adds the change of the new path.
			_changes[filePath] = existing with
			{
				PrimaryPath = filePath,
				SecondaryPath = filePath,
				SecondaryKind = FileChangeKind.Changed,
			};

			return;
		}

		// A deleted file that came from another path leaves that path deleted, and no rename.
		_ = _changes.TryRemove(filePath, out _);

		if (existing.PrimaryOldPath is not null)
			AddEarlierDelete(existing.PrimaryOldPath);
	}

	/// <summary>Drains all pending changes into a batch ready for forwarding.</summary>
	/// <returns>The drained file change batch in first-pending order; the coalescer is empty afterwards.</returns>
	internal FileChangeBatch DrainBatch()
	{
		var drainedChanges = new List<CoalescedFileChange>();

		lock (_syncRoot)
		{
			foreach (KeyValuePair<string, CoalescedFileChange> entry in _changes)
			{
				if (_changes.TryRemove(entry.Key, out CoalescedFileChange change))
					drainedChanges.Add(change);
			}
		}

		drainedChanges.Sort(static (left, right) => left.Sequence.CompareTo(right.Sequence));

		var changes = new List<FileChange>(drainedChanges.Count);

		for (int i = 0; i < drainedChanges.Count; i++)
		{
			changes.Add(
				drainedChanges[i].PrimaryKind == FileChangeKind.Renamed
					? new FileChange(drainedChanges[i].PrimaryPath, FileChangeKind.Renamed, drainedChanges[i].PrimaryOldPath)
					: new FileChange(drainedChanges[i].PrimaryPath, drainedChanges[i].PrimaryKind)
			);

			if (drainedChanges[i].SecondaryPath is string secondaryPath && drainedChanges[i].SecondaryKind is FileChangeKind secondaryKind)
				changes.Add(new FileChange(secondaryPath, secondaryKind));
		}

		return new FileChangeBatch(changes);
	}

	/// <summary>Combines an existing and incoming change into the effective change that should be forwarded.</summary>
	/// <param name="existing">The buffered change already stored for the path.</param>
	/// <param name="incomingPath">The path casing of the incoming change.</param>
	/// <param name="incoming">The new incoming change kind.</param>
	/// <param name="combined">Receives the coalesced effective change state when one remains.</param>
	/// <returns>
	/// <see langword="true"/> when a coalesced change should remain buffered; otherwise, <see langword="false"/>.
	/// </returns>
	private static bool TryCombine(CoalescedFileChange existing, string incomingPath, FileChangeKind incoming, out CoalescedFileChange combined)
	{
		if (existing.SecondaryKind is FileChangeKind secondaryKind)
		{
			combined = CombineDeleteCreatePair(existing, incomingPath, secondaryKind, incoming);
			return true;
		}

		switch (existing.PrimaryKind)
		{
			case FileChangeKind.Created:
				if (incoming == FileChangeKind.Deleted)
				{
					// A same-path create/delete pair within one debounce window cancels. A case-only replacement
					// must stay observable: the delete belongs to the previous casing and the server has to learn
					// the removed and the new casing instead of never seeing the change at all.
					if (string.Equals(existing.PrimaryPath, incomingPath, StringComparison.Ordinal))
					{
						combined = default;
						return false;
					}

					combined = existing with { SecondaryPath = incomingPath, SecondaryKind = FileChangeKind.Deleted };
					return true;
				}

				combined = existing with { PrimaryPath = incomingPath };
				return true;

			case FileChangeKind.Changed:
				combined = incoming switch
				{
					FileChangeKind.Created => existing with { PrimaryPath = incomingPath, PrimaryKind = FileChangeKind.Created },
					FileChangeKind.Deleted => existing with { PrimaryPath = incomingPath, PrimaryKind = FileChangeKind.Deleted },
					_ => existing with { PrimaryPath = incomingPath },
				};

				return true;

			case FileChangeKind.Deleted:
				combined =
					incoming == FileChangeKind.Created
						? existing with
						{
							SecondaryPath = incomingPath,
							SecondaryKind = FileChangeKind.Created,
						}
						: existing with
						{
							PrimaryPath = incomingPath,
						};

				return true;

			default:
				combined = existing with { PrimaryPath = incomingPath };
				return true;
		}
	}

	private static CoalescedFileChange CombineDeleteCreatePair(
		CoalescedFileChange existing,
		string incomingPath,
		FileChangeKind secondaryKind,
		FileChangeKind incoming
	)
	{
		if (existing.PrimaryKind == FileChangeKind.Created && secondaryKind == FileChangeKind.Deleted)
		{
			// The pairing is a case-only create followed by a delete of the previous casing, and this third event
			// supersedes it: the pending delete does not describe the tree. A later delete makes the final state
			// deleted; anything else leaves the path created at the latest casing.
			return incoming == FileChangeKind.Deleted
				? existing with
				{
					PrimaryPath = incomingPath,
					PrimaryKind = FileChangeKind.Deleted,
					SecondaryPath = null,
					SecondaryKind = null,
				}
				: existing with
				{
					PrimaryPath = incomingPath,
					SecondaryPath = null,
					SecondaryKind = null,
				};
		}

		if (existing.PrimaryKind != FileChangeKind.Deleted || secondaryKind != FileChangeKind.Created)
			return existing;

		if (incoming == FileChangeKind.Deleted)
			return existing with { SecondaryPath = null, SecondaryKind = null };

		// A later create keeps the delete/create replacement observable and refreshes the preserved create casing.
		return incoming == FileChangeKind.Created ? existing with { SecondaryPath = incomingPath } : existing;
	}
}
