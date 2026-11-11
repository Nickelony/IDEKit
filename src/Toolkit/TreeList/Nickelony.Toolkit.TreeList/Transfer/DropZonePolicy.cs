namespace Nickelony.Toolkit.TreeList;

/// <summary>How the rows of a tree accept a drop, which follows from whether the order of the items is the user's.</summary>
public enum DropZonePolicy
{
	/// <summary>The user orders the items: a row splits into before, inside and after zones.</summary>
	Reorderable = 0,

	/// <summary>The source orders the items, as a file system does: only a container takes a drop, and a drop on a leaf goes to its parent.</summary>
	Sorted = 1,
}
