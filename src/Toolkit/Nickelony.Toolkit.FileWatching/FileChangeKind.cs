namespace Nickelony.Toolkit.FileWatching;

/// <summary>Classifies how a watched file changed.</summary>
/// <remarks>
/// The enum can grow as the watcher reports another kind of change, so a host that switches over it keeps a default branch.
/// </remarks>
public enum FileChangeKind
{
	/// <summary>The file was created.</summary>
	Created = 1,

	/// <summary>The file content or metadata changed.</summary>
	Changed = 2,

	/// <summary>The file was deleted.</summary>
	Deleted = 3,
}
