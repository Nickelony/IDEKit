namespace Nickelony.Toolkit.FileWatching;

/// <summary>Represents a batch of file changes ready to forward to the owner.</summary>
public sealed class FileChangeBatch
{
	/// <param name="entries">The entries captured for the batch.</param>
	/// <exception cref="ArgumentNullException"><paramref name="entries"/> is <see langword="null"/>.</exception>
	public FileChangeBatch(IEnumerable<FileChange> entries)
		: this(entries, []) { }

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
}
