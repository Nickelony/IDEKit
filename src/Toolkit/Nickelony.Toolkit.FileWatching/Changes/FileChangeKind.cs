namespace Nickelony.Toolkit.FileWatching;

/// <summary>Classifies how a watched file changed.</summary>
/// <remarks>
/// The set is closed because a watched file is created, changed, or deleted, so a <see langword="switch"/> over it
/// needs no default branch.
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
