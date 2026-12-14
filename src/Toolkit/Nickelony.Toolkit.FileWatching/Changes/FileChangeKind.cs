namespace Nickelony.Toolkit.FileWatching;

/// <summary>Classifies how a watched file changed.</summary>
/// <remarks>
/// A watcher reports <see cref="Created"/>, <see cref="Changed"/> and <see cref="Deleted"/>
/// unless the host asks for <c>FileWatcherOptions.ReportRenames</c>, so a host that leaves it off needs
/// no branch for <see cref="Renamed"/>. A host that switches over the kind keeps a default branch, because a later
/// member can join the set.
/// </remarks>
public enum FileChangeKind
{
	/// <summary>The file was created.</summary>
	Created = 1,

	/// <summary>The file content or metadata changed.</summary>
	Changed = 2,

	/// <summary>The file was deleted.</summary>
	Deleted = 3,

	/// <summary>
	/// The file moved from <see cref="FileChange.OldFilePath"/> to <see cref="FileChange.FilePath"/>; a watcher reports
	/// it only when <c>FileWatcherOptions.ReportRenames</c> is on.
	/// </summary>
	/// <remarks>
	/// A renamed change is a promise and its absence is not: a rename that the watcher could not pair stays a deletion
	/// of the old path and a creation of the new path, as a move between folders does on Windows. The new path
	/// can be a file that the host knows, which the rename replaced, and the old path can be one that the host
	/// does not know. The kind says that the file moved, not that it holds what the host last read, so a host that
	/// carries text across a rename checks the new file, by a reload or a comparison.
	/// </remarks>
	Renamed = 4,
}
