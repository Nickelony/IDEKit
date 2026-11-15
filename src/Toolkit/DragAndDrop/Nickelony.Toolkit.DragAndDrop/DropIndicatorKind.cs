namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>What an adapter draws to show where a drop would land.</summary>
public enum DropIndicatorKind
{
	/// <summary>Nothing: the pointer is not over a place that accepts the drop.</summary>
	None = 0,

	/// <summary>A line between two items, at the level the dropped items would appear.</summary>
	Line = 1,

	/// <summary>A highlight of one item: the drop goes inside it.</summary>
	Item = 2,

	/// <summary>A highlight of an item and the items below it: the drop goes inside an expanded container.</summary>
	Subtree = 3,

	/// <summary>A highlight of the whole control: the drop goes to its top level.</summary>
	Target = 4,
}
