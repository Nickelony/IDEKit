namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class DropZoneCalculatorTests
{
	private static readonly DropRowDescriptor s_leaf = new(Key: "leaf", Depth: 2, IsContainer: false, IsExpanded: false) { HasParent = true, ParentKey = "parent" };
	private static readonly DropRowDescriptor s_closed = new(Key: "closed", Depth: 1, IsContainer: true, IsExpanded: false) { HasParent = true, ParentKey = "top" };
	private static readonly DropRowDescriptor s_open = new(Key: "open", Depth: 1, IsContainer: true, IsExpanded: true) { HasParent = true, ParentKey = "top" };

	private static TreeListHit At(double y) => new(RowIndex: 4, YFraction: y, XOffset: 20.0, SegmentIndex: -1);

	[TestMethod]
	[DataRow(0.0, DropPlacementKind.Before)]
	[DataRow(0.49, DropPlacementKind.Before)]
	[DataRow(0.5, DropPlacementKind.After)]
	[DataRow(1.0, DropPlacementKind.After)]
	public void AReorderableLeaf_SplitsAtHalfItsHeight(double y, DropPlacementKind expected)
	{
		DropPosition position = DropZoneCalculator.Resolve(At(y), s_leaf, DropZonePolicy.Reorderable);

		Assert.AreEqual(expected, position.Placement);
		Assert.AreEqual("leaf", position.TargetKey);
		Assert.AreEqual(2, position.Level);
	}

	[TestMethod]
	[DataRow(0.0, DropPlacementKind.Before)]
	[DataRow(0.2499, DropPlacementKind.Before)]
	[DataRow(0.25, DropPlacementKind.Inside)]
	[DataRow(0.5, DropPlacementKind.Inside)]
	[DataRow(0.7499, DropPlacementKind.Inside)]
	[DataRow(0.75, DropPlacementKind.After)]
	[DataRow(1.0, DropPlacementKind.After)]
	public void AReorderableCollapsedContainer_SplitsIntoQuartersWithAMiddleBand(double y, DropPlacementKind expected)
	{
		DropPosition position = DropZoneCalculator.Resolve(At(y), s_closed, DropZonePolicy.Reorderable);
		Assert.AreEqual(expected, position.Placement);
	}

	[TestMethod]
	public void AnExpandedContainer_TurnsTheLowerBandIntoTheFirstChild()
	{
		DropPosition position = DropZoneCalculator.Resolve(At(0.9), s_open, DropZonePolicy.Reorderable);

		Assert.AreEqual(DropPlacementKind.FirstChild, position.Placement);
		Assert.AreEqual("open", position.TargetKey);
		Assert.AreEqual(2, position.Level);
	}

	[TestMethod]
	public void InsideAContainer_TheItemsAppearOneLevelDeeper()
	{
		DropPosition position = DropZoneCalculator.Resolve(At(0.5), s_closed, DropZonePolicy.Reorderable);
		Assert.AreEqual(2, position.Level);
	}

	[TestMethod]
	public void EveryHeightFallsInExactlyOneZone()
	{
		for (int step = 0; step <= 100; step++)
		{
			DropPosition position = DropZoneCalculator.Resolve(At(step / 100.0), s_closed, DropZonePolicy.Reorderable);
			Assert.IsTrue(Enum.IsDefined(position.Placement), $"height {step} percent");
		}
	}

	[TestMethod]
	public void ASortedContainer_AlwaysTakesTheDropInsideAtEveryHeight()
	{
		foreach (double y in new[] { 0.0, 0.3, 0.6, 1.0 })
		{
			DropPosition position = DropZoneCalculator.Resolve(At(y), s_closed, DropZonePolicy.Sorted);

			Assert.AreEqual(DropPlacementKind.Inside, position.Placement);
			Assert.AreEqual("closed", position.TargetKey);
			Assert.IsFalse(position.IsBubbled);
		}
	}

	[TestMethod]
	public void ASortedLeaf_BubblesTheDropToItsParent()
	{
		DropPosition position = DropZoneCalculator.Resolve(At(0.5), s_leaf, DropZonePolicy.Sorted);

		Assert.AreEqual(DropPlacementKind.Inside, position.Placement);
		Assert.AreEqual("parent", position.TargetKey);
		Assert.IsTrue(position.IsBubbled);
	}

	[TestMethod]
	public void ASortedTopLevelLeaf_BubblesTheDropToTheRoot()
	{
		DropRowDescriptor topLeaf = new(Key: "file", Depth: 0, IsContainer: false, IsExpanded: false);

		DropPosition position = DropZoneCalculator.Resolve(At(0.5), topLeaf, DropZonePolicy.Sorted);

		Assert.IsTrue(position.IsRoot);
		Assert.IsTrue(position.IsBubbled);
	}

	[TestMethod]
	public void OverEmptySpace_TheDropGoesToTheRoot()
	{
		DropPosition position = DropZoneCalculator.Resolve(TreeListHit.None, row: null, DropZonePolicy.Reorderable);

		Assert.IsTrue(position.IsRoot);
		Assert.AreEqual(DropPlacementKind.Inside, position.Placement);
	}

	[TestMethod]
	public void TheSegmentOfACompactRow_IsKeptOnAnInsideDrop()
	{
		TreeListHit hit = new(RowIndex: 4, YFraction: 0.5, XOffset: 80.0, SegmentIndex: 1);

		DropPosition position = DropZoneCalculator.Resolve(hit, s_closed, DropZonePolicy.Sorted);

		Assert.AreEqual(1, position.SegmentIndex);
	}
}
