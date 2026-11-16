namespace Nickelony.Toolkit.FileWatching;

/// <summary>Represents a batch of file changes ready to forward to the owner.</summary>
public sealed class FileChangeBatch
{
	/// <summary>Creates a batch of the entries, with no locked change.</summary>
	/// <param name="entries">The entries captured for the batch.</param>
	/// <exception cref="ArgumentNullException"><paramref name="entries"/> is <see langword="null"/>.</exception>
	public FileChangeBatch(IEnumerable<FileChange> entries)
		: this(entries, []) { }

	/// <summary>Creates a batch of the entries that also names the changes whose file stayed locked.</summary>
	/// <param name="entries">The entries captured for the batch.</param>
	/// <param name="lockedChanges">The changes whose file stayed locked until the wait ran out.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="entries"/> or <paramref name="lockedChanges"/> is <see langword="null"/>.
	/// </exception>
	public FileChangeBatch(IEnumerable<FileChange> entries, IEnumerable<FileChange> lockedChanges)
	{
		ArgumentNullException.ThrowIfNull(entries);
		ArgumentNullException.ThrowIfNull(lockedChanges);

		Entries = Array.AsReadOnly([.. entries]);
		LockedChanges = Array.AsReadOnly([.. lockedChanges]);
	}

	/// <summary>The changes of the batch, in dispatch order.</summary>
	public IReadOnlyList<FileChange> Entries { get; }

	/// <summary>The changes of files that stayed locked until the locked-file wait of the watcher ran out.</summary>
	/// <remarks>
	/// A locked change is held out of <see cref="Entries"/> because its file did not open for reading, and a batch
	/// holds one only when the watcher waits for locked files. A host that applies only <see cref="Entries"/>
	/// to the tracked snapshot leaves the file unapplied, so a later recovery or rescan reports it again.
	/// </remarks>
	public IReadOnlyList<FileChange> LockedChanges { get; }

	/// <summary>The number of changes in <see cref="Entries"/>.</summary>
	public int Count => Entries.Count;

	/// <summary>
	/// Folds each delete that a create of the same path follows,
	/// with nothing else on that path between them, into one <see cref="FileChangeKind.Changed"/> at the place
	/// of the delete.
	/// </summary>
	/// <returns>
	/// This batch when nothing folds; otherwise, a batch with the folded entries
	/// and the same <see cref="LockedChanges"/>.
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

		for (int index = 0; index < Entries.Count; index++)
		{
			FileChange change = Entries[index];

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
				folded ??= [.. Entries.Take(index)];
				folded[deleteIndex] = new FileChange(change.FilePath, FileChangeKind.Changed);

				continue;
			}

			folded?.Add(change);
		}

		return folded is null ? this : new FileChangeBatch(folded, LockedChanges);
	}
}
