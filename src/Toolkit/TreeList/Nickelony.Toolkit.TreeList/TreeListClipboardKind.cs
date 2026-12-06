namespace Nickelony.Toolkit.TreeList;

/// <summary>What a clipboard key of a tree list asks the host to do.</summary>
/// <remarks>
/// The enum can grow as a tree list asks the host for another clipboard action, so a host that switches over it keeps a
/// default branch.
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
