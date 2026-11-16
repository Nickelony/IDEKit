namespace Nickelony.Toolkit.DragAndDrop.Adapters;

/// <summary>
/// Turns the pointer position over an item into the placement of a drop, as a pure function of fractions.
/// </summary>
/// <remarks>
/// The zones are values and not flags,
/// so no extent belongs to two of them. A reorderable leaf splits at half its extent. A reorderable container splits
/// at a quarter and three quarters: before, inside, then after, or, for an expanded container, as its first child.
/// A drop after the last item of a nested container lands beside the container when the pointer is that far left.
/// </remarks>
public static class DropZoneCalculator
{
	private const double UpperQuarter = 0.25;
	private const double LowerQuarter = 0.75;

	/// <summary>Resolves the placement of a drop.</summary>
	/// <param name="hit">Where the pointer is.</param>
	/// <param name="item">The item under the pointer, or <see langword="null"/> over empty space.</param>
	/// <param name="policy">How the target accepts a drop.</param>
	/// <returns>The placement; over empty space the top level.</returns>
	public static DropPosition Resolve(in DropHit hit, DropItemDescriptor? item, DropZonePolicy policy)
	{
		if (item is null)
			return new DropPosition(TargetKey: null, DropPlacementKind.Inside, Level: 0);

		return policy == DropZonePolicy.Sorted ? ResolveSorted(hit, item) : ResolveReorderable(hit, item);
	}

	private static DropPosition ResolveSorted(in DropHit hit, DropItemDescriptor item)
	{
		if (item.IsContainer)
			return new DropPosition(item.Key, DropPlacementKind.Inside, item.Depth + 1) { SegmentIndex = hit.SegmentIndex };

		return item.HasParent
			? new DropPosition(item.ParentKey, DropPlacementKind.Inside, item.Depth) { IsBubbled = true }
			: new DropPosition(TargetKey: null, DropPlacementKind.Inside, Level: 0) { IsBubbled = true };
	}

	private static DropPosition ResolveReorderable(in DropHit hit, DropItemDescriptor item)
	{
		double fraction = hit.Fraction;

		if (!item.IsContainer)
			return fraction < 0.5 ? new DropPosition(item.Key, DropPlacementKind.Before, item.Depth) : ResolveAfter(hit, item);

		if (fraction < UpperQuarter)
			return new DropPosition(item.Key, DropPlacementKind.Before, item.Depth);

		if (fraction < LowerQuarter)
			return new DropPosition(item.Key, DropPlacementKind.Inside, item.Depth + 1) { SegmentIndex = hit.SegmentIndex };

		return item.IsExpanded ? new DropPosition(item.Key, DropPlacementKind.FirstChild, item.Depth + 1) : ResolveAfter(hit, item);
	}

	// A drop after the last item of a nested container lands at the level under the pointer: at the depth of the item, or beside the nearest
	// ancestor that the item closes whose depth the pointer reaches, and not further out than the outermost ancestor that the item closes.
	private static DropPosition ResolveAfter(in DropHit hit, DropItemDescriptor item)
	{
		if (hit.PointerLevel < 0 || hit.PointerLevel >= item.Depth || item.ClosedAncestors.Count == 0)
			return new DropPosition(item.Key, DropPlacementKind.After, item.Depth);

		int depth = Math.Max(hit.PointerLevel, item.Depth - item.ClosedAncestors.Count);

		foreach ((object key, int ancestorDepth) in item.ClosedAncestors)
		{
			if (ancestorDepth == depth)
				return new DropPosition(key, DropPlacementKind.After, ancestorDepth);
		}

		return new DropPosition(item.Key, DropPlacementKind.After, item.Depth);
	}
}
