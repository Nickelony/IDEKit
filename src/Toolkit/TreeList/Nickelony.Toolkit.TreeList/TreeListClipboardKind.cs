namespace Nickelony.Toolkit.TreeList;

/// <summary>What a clipboard key of a tree list asks the host to do.</summary>
/// <remarks>
/// The set is closed because the clipboard of a file manager cuts, copies and pastes, so a <see langword="switch"/>
/// over it needs no default branch.
/// </remarks>
public enum TreeListClipboardKind
{
	/// <summary>Puts the selected items on the clipboard and marks them to move when they are pasted.</summary>
	Cut = 0,

	/// <summary>Puts the selected items on the clipboard.</summary>
	Copy = 1,

	/// <summary>
	/// Brings what the clipboard holds into the current item, or into the tree itself when no row is current.
	/// </summary>
	Paste = 2,
}
