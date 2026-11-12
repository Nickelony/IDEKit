namespace Nickelony.Toolkit.TreeList;

/// <summary>Turns the pointer position over a row into the placement of a drop, as a pure function of fractions.</summary>
/// <remarks>
/// The zones are values and not flags, so no height belongs to two of them. A reorderable leaf splits at half its height. A reorderable container
/// splits at a quarter and three quarters: before, inside, then after, or, for an expanded container, as its first child. A drop after the last row
/// of a nested container lands beside the container when the pointer is that far left.
/// </remarks>
internal static class DropZoneCalculator
{
	private const double UpperQuarter = 0.25;
	private const double LowerQuarter = 0.75;

	/// <summary>Resolves the placement of a drop.</summary>
	/// <param name="hit">Where the pointer is.</param>
	/// <param name="row">The row under the pointer, or <see langword="null"/> over empty space.</param>
	/// <param name="policy">How the tree accepts a drop.</param>
	/// <returns>The placement; over empty space the top level.</returns>
	internal static DropPosition Resolve(TreeListHit hit, DropRowDescriptor? row, DropZonePolicy policy)
	{
		if (row is null)
			return new DropPosition(TargetKey: null, DropPlacementKind.Inside, Level: 0);

		return policy == DropZonePolicy.Sorted ? ResolveSorted(hit, row) : ResolveReorderable(hit, row);
	}

	private static DropPosition ResolveSorted(TreeListHit hit, DropRowDescriptor row)
	{
		if (row.IsContainer)
			return new DropPosition(row.Key, DropPlacementKind.Inside, row.Depth + 1) { SegmentIndex = hit.SegmentIndex };

		return row.HasParent
			? new DropPosition(row.ParentKey, DropPlacementKind.Inside, row.Depth) { IsBubbled = true }
			: new DropPosition(TargetKey: null, DropPlacementKind.Inside, Level: 0) { IsBubbled = true };
	}

	private static DropPosition ResolveReorderable(TreeListHit hit, DropRowDescriptor row)
	{
		double y = hit.YFraction;

		if (!row.IsContainer)
			return y < 0.5 ? new DropPosition(row.Key, DropPlacementKind.Before, row.Depth) : ResolveAfter(hit, row);

		if (y < UpperQuarter)
			return new DropPosition(row.Key, DropPlacementKind.Before, row.Depth);

		if (y < LowerQuarter)
			return new DropPosition(row.Key, DropPlacementKind.Inside, row.Depth + 1) { SegmentIndex = hit.SegmentIndex };

		return row.IsExpanded ? new DropPosition(row.Key, DropPlacementKind.FirstChild, row.Depth + 1) : ResolveAfter(hit, row);
	}

	// A drop after the last row of a nested container lands at the level under the pointer: at the depth of the row, or beside the nearest
	// ancestor that the row closes whose depth the pointer reaches, and not further out than the outermost ancestor that the row closes.
	private static DropPosition ResolveAfter(TreeListHit hit, DropRowDescriptor row)
	{
		if (hit.PointerLevel < 0 || hit.PointerLevel >= row.Depth || row.ClosedAncestors.Count == 0)
			return new DropPosition(row.Key, DropPlacementKind.After, row.Depth);

		int depth = Math.Max(hit.PointerLevel, row.Depth - row.ClosedAncestors.Count);

		foreach ((object key, int ancestorDepth) in row.ClosedAncestors)
		{
			if (ancestorDepth == depth)
				return new DropPosition(key, DropPlacementKind.After, ancestorDepth);
		}

		return new DropPosition(row.Key, DropPlacementKind.After, row.Depth);
	}
}
