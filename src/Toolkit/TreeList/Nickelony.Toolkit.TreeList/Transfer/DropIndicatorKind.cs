namespace Nickelony.Toolkit.TreeList;

/// <summary>What an adapter draws to show where a drop would land.</summary>
public enum DropIndicatorKind
{
	/// <summary>Nothing: the pointer is not over a place that accepts the drop.</summary>
	None = 0,

	/// <summary>A line between two rows, at the level the dropped items would appear.</summary>
	Line = 1,

	/// <summary>A highlight of one row: the drop goes inside it.</summary>
	Row = 2,

	/// <summary>A highlight of a row and the rows below it: the drop goes inside an expanded container.</summary>
	Subtree = 3,

	/// <summary>A highlight of the whole list: the drop goes to the top level.</summary>
	Root = 4,
}
