namespace Nickelony.Toolkit.TreeList;

/// <summary>A key of the keyboard model of a tree list, as the adapters map the keys of their toolkit.</summary>
/// <remarks>
/// The enum can grow as the keyboard model of a tree list gains another key, so a host that switches over it keeps a
/// default branch.
/// </remarks>
public enum TreeListKeyKind
{
	/// <summary>The up arrow: the previous row.</summary>
	Up = 0,

	/// <summary>The down arrow: the next row.</summary>
	Down = 1,

	/// <summary>Page up: one page of rows back.</summary>
	PageUp = 2,

	/// <summary>Page down: one page of rows forward.</summary>
	PageDown = 3,

	/// <summary>Home: the first row.</summary>
	Home = 4,

	/// <summary>End: the last row.</summary>
	End = 5,

	/// <summary>The left arrow: collapses the current row, otherwise moves to its parent.</summary>
	Left = 6,

	/// <summary>The right arrow: expands the current row, otherwise moves to its first child.</summary>
	Right = 7,

	/// <summary>Space: with Control, toggles the selection of the current row.</summary>
	Space = 8,

	/// <summary>Enter: activates the selected rows.</summary>
	Enter = 9,

	/// <summary>F2: begins the rename of the current row.</summary>
	Rename = 10,

	/// <summary>Delete: asks the host to delete the selected rows.</summary>
	Delete = 11,

	/// <summary>The multiply key: expands the current row and everything below it.</summary>
	ExpandSubtree = 12,

	/// <summary>Control+A: selects every visible row.</summary>
	SelectAll = 13,

	/// <summary>Escape: cancels an edit in progress.</summary>
	Escape = 14,

	/// <summary>Control+X: asks the host to cut the selected rows.</summary>
	Cut = 15,

	/// <summary>Control+C: asks the host to copy the selected rows.</summary>
	Copy = 16,

	/// <summary>Control+V: asks the host to paste into the current row.</summary>
	Paste = 17,

	/// <summary>Control+F: opens the filter box.</summary>
	Filter = 18,
}
