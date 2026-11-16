namespace Nickelony.Toolkit.DragAndDrop.Adapters;

/// <summary>Where the pointer is over a control, as the adapter measured it from its hit test.</summary>
/// <param name="ItemIndex">The index of the item under the pointer, or -1 over empty space.</param>
/// <param name="Fraction">
/// How far along the layout axis the pointer is inside the item, from 0 at its start edge to 1 at its end edge.
/// </param>
/// <param name="Offset">
/// The distance across the layout axis in device-independent units from the start edge of the item.
/// </param>
/// <param name="SegmentIndex">
/// The index of the segment of a compact item under the pointer, or -1 when the item has no segments.
/// </param>
/// <param name="PointerLevel">
/// The level of the tree that the offset of the pointer stands for, which is the offset divided by the indent
/// of a level, or -1 when the adapter does not measure it. A reorderable target uses it to drop after the last child
/// of a nested container beside the container.
/// </param>
/// <remarks>
/// A hit is built for every pointer event, so it is a value type that the calculator takes by <see langword="in"/>.
/// </remarks>
public readonly record struct DropHit(int ItemIndex, double Fraction, double Offset, int SegmentIndex, int PointerLevel = -1)
{
	/// <summary>The hit over empty space after the last item.</summary>
	public static DropHit None => new(ItemIndex: -1, Fraction: 0.0, Offset: 0.0, SegmentIndex: -1);

	/// <summary>Whether an item is under the pointer.</summary>
	public bool HasItem => ItemIndex >= 0;
}
