using System.Collections;

#if AVALONIA
namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else
namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif

/// <summary>One row of a tree that is shown: an item, its container and where it sits among the others.</summary>
/// <param name="Item">The item of the row, which is its container for a tree built of containers.</param>
/// <param name="Container">The container of the row, as an object so the layout names no engine type.</param>
/// <param name="Depth">The number of ancestors.</param>
/// <param name="ParentRow">The index of the row of the parent, or -1 for a top-level row.</param>
/// <param name="ChildList">
/// The list that holds the children of the item, or <see langword="null"/> for an item that cannot hold any.
/// </param>
/// <param name="SiblingList">
/// The list that holds the item, which is the child list of its parent or the list of the control.
/// </param>
/// <param name="IsExpanded">Whether the container shows its children.</param>
/// <param name="Bounds">
/// Where the header of the row sits, relative to the control; its index is the index of the row.
/// </param>
/// <remarks>
/// The seam builds the rows for every pointer event, so the record is a value type.
/// </remarks>
internal readonly record struct TreeRowInfo(
	object? Item,
	object Container,
	int Depth,
	int ParentRow,
	IList? ChildList,
	IList? SiblingList,
	bool IsExpanded,
	ItemBounds Bounds
);
