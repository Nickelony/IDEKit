namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>Where a drop lands.</summary>
/// <param name="TargetKey">
/// The key of the item the placement refers to, or <see langword="null"/> when the drop targets the top level.
/// </param>
/// <param name="Placement">Where the drop lands relative to the target.</param>
/// <param name="Level">The depth at which the dropped items appear.</param>
/// <remarks>
/// A position is built for every pointer event, so it is a value type that the coordinators take
/// by <see langword="in"/>.
/// </remarks>
public readonly record struct DropPosition(object? TargetKey, DropPlacementKind Placement, int Level)
{
	/// <summary>Whether the drop targets the top level rather than an item.</summary>
	public bool IsRoot => TargetKey is null;

	/// <summary>Whether the pointer was over a leaf that cannot take a drop, so the zone moved to the parent.</summary>
	public bool IsBubbled { get; init; }

	/// <summary>The index of the segment of a compact row that the drop targets, or -1.</summary>
	public int SegmentIndex { get; init; } = -1;
}
