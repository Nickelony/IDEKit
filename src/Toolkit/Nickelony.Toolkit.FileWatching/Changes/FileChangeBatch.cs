namespace Nickelony.Toolkit.FileWatching;

/// <summary>Represents a batch of file changes ready to forward to the owner.</summary>
public sealed class FileChangeBatch
{
	/// <summary>Creates a batch of the changes, with no locked change.</summary>
	/// <param name="changes">The changes captured for the batch.</param>
	/// <exception cref="ArgumentNullException"><paramref name="changes"/> is <see langword="null"/>.</exception>
	public FileChangeBatch(IEnumerable<FileChange> changes)
		: this(changes, []) { }

	/// <summary>Creates a batch of the changes that also names the changes whose file stayed locked.</summary>
	/// <param name="changes">The changes captured for the batch.</param>
	/// <param name="lockedChanges">
	/// The changes whose file stayed locked until the wait ran out, which are a subset of <paramref name="changes"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="changes"/> or <paramref name="lockedChanges"/> is <see langword="null"/>.
	/// </exception>
	public FileChangeBatch(IEnumerable<FileChange> changes, IEnumerable<FileChange> lockedChanges)
	{
		ArgumentNullException.ThrowIfNull(changes);
		ArgumentNullException.ThrowIfNull(lockedChanges);

		Changes = Array.AsReadOnly([.. changes]);
		LockedChanges = Array.AsReadOnly([.. lockedChanges]);
	}

	/// <summary>The changes of the batch, in dispatch order.</summary>
	public IReadOnlyList<FileChange> Changes { get; }

	/// <summary>
	/// The changes of <see cref="Changes"/> whose file stayed locked until the locked-file wait of the watcher ran out.
	/// </summary>
	/// <remarks>
	/// A batch holds a locked change only when the watcher waits for locked files. The change is in <see cref="Changes"/>
	/// too, so a host that applies <see cref="Changes"/> applies it, and a read of its file then fails in the host's own read
	/// path if another program still holds the file. A host that wants to say which files were locked reads this list.
	/// </remarks>
	public IReadOnlyList<FileChange> LockedChanges { get; }

	/// <summary>The number of changes in <see cref="Changes"/>.</summary>
	public int Count => Changes.Count;

	/// <summary>
	/// Folds each delete that a create of the same path follows,
	/// with nothing else on that path between them, into one <see cref="FileChangeKind.Changed"/> at the place
	/// of the delete.
	/// </summary>
	/// <returns>
	/// This batch when nothing folds; otherwise, a batch with the folded changes
	/// and the same <see cref="LockedChanges"/>, in which a change that folded stands as the change that it became.
	/// </returns>
	/// <remarks>
	/// A program that saves through a replace shows the file as deleted and created again, and the pair
	/// means the file changed. Paths compare by ordinal, so a replacement that changes only the casing stays a delete
	/// and a create, and so does a pair whose path is a folder now, because the folder that took the place of the old
	/// item changes what a tree lists.
	/// </remarks>
	internal FileChangeBatch FoldReplacements()
	{
		Dictionary<string, int>? openDeletes = null;
		List<FileChange>? folded = null;
		List<FileChange>? locked = null;

		for (int index = 0; index < Changes.Count; index++)
		{
			FileChange change = Changes[index];

			if (change.Kind == FileChangeKind.Deleted)
			{
				openDeletes ??= new Dictionary<string, int>(StringComparer.Ordinal);
				openDeletes[change.FilePath] = folded?.Count ?? index;
			}
			else if (
				openDeletes is not null
				&& openDeletes.Remove(change.FilePath, out int deleteIndex)
				&& change.Kind == FileChangeKind.Created
				&& !Directory.Exists(change.FilePath)
			)
			{
				folded ??= [.. Changes.Take(index)];

				var replacement = new FileChange(change.FilePath, FileChangeKind.Changed);

				folded[deleteIndex] = replacement;

				// A locked change that folds stays named as locked, in the place of the change that it became.
				if (LockedChanges.Contains(change))
				{
					locked ??= [.. LockedChanges];
					locked[locked.IndexOf(change)] = replacement;
				}

				continue;
			}

			folded?.Add(change);
		}

		return folded is null ? this : new FileChangeBatch(folded, locked ?? LockedChanges);
	}
}
