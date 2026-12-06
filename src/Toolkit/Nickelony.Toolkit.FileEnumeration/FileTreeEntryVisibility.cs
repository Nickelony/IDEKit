namespace Nickelony.Toolkit.FileEnumeration;

/// <summary>
/// Specifies how a tree or a file list treats one entry that a <see cref="FileTreeEntryFilter"/> judged.
/// </summary>
/// <remarks>
/// The enum can grow as a tree learns another way to show an entry, and an existing value keeps its meaning.
/// </remarks>
public enum FileTreeEntryVisibility
{
	/// <summary>The entry shows at full strength.</summary>
	Shown = 0,

	/// <summary>
	/// A tree shows the entry dimmed, and dims everything below a dimmed folder too; a file list
	/// leaves it out, because it lists only what is shown at full strength.
	/// </summary>
	Dimmed = 1,

	/// <summary>The entry is left out, and a folder is not entered, so nothing below it shows either.</summary>
	Hidden = 2,
}
