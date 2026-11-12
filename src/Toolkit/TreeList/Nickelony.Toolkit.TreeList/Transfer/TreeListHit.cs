namespace Nickelony.Toolkit.TreeList;

/// <summary>Where the pointer is over the list, as the adapter measured it from its hit test.</summary>
/// <param name="RowIndex">The index of the row under the pointer, or -1 over empty space.</param>
/// <param name="YFraction">How far down the row the pointer is, from 0 at its top edge to 1 at its bottom edge.</param>
/// <param name="XOffset">The horizontal distance in device-independent units from the left edge of the row.</param>
/// <param name="SegmentIndex">The index of the segment of a compact row under the pointer, or -1 when the row has no segments.</param>
/// <param name="PointerLevel">
/// The level of the tree that the horizontal position of the pointer stands for, which is the offset divided by the indent of a level,
/// or -1 when the adapter does not measure it. A reorderable tree uses it to drop after the last child of a nested container beside the container.
/// </param>
public readonly record struct TreeListHit(int RowIndex, double YFraction, double XOffset, int SegmentIndex, int PointerLevel = -1)
{
	/// <summary>The hit over empty space below the last row.</summary>
	public static TreeListHit None => new(RowIndex: -1, YFraction: 0.0, XOffset: 0.0, SegmentIndex: -1);

	/// <summary>Whether a row is under the pointer.</summary>
	public bool HasRow => RowIndex >= 0;
}
