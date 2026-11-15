namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>Where a drop lands relative to the item it targets.</summary>
public enum DropPlacementKind
{
	/// <summary>Into the target, which becomes the parent of the dropped items.</summary>
	Inside = 0,

	/// <summary>Between the target and the item before it, as its previous sibling.</summary>
	Before = 1,

	/// <summary>Between the target and the item after it, as its next sibling.</summary>
	After = 2,

	/// <summary>Into the target as its first child, below the expanded target item.</summary>
	FirstChild = 3,
}
