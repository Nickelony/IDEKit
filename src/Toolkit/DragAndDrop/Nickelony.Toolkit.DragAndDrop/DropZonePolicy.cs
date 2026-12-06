namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// How the items of a target accept a drop, which follows from whether the order of the items is the user's.
/// </summary>
/// <remarks>
/// The set is closed because the order of the items of a target either belongs to the user or does not.
/// </remarks>
public enum DropZonePolicy
{
	/// <summary>The user orders the items: an item splits into before, inside and after zones.</summary>
	Reorderable = 0,

	/// <summary>
	/// The source orders the items, as a file system does: only a container takes a drop, and a drop on a leaf goes
	/// to its parent.
	/// </summary>
	Sorted = 1,
}
