namespace Nickelony.Toolkit.TreeList;

/// <summary>Where a drop lands relative to the row it targets.</summary>
public enum DropPlacementKind
{
	/// <summary>Into the target, which becomes the parent of the dropped items.</summary>
	Inside = 0,

	/// <summary>Between the target and the row before it, as its previous sibling.</summary>
	Before = 1,

	/// <summary>Between the target and the row after it, as its next sibling.</summary>
	After = 2,

	/// <summary>Into the target as its first child, below the expanded target row.</summary>
	FirstChild = 3,
}
