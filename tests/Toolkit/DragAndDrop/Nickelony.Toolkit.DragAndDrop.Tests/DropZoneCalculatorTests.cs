namespace Nickelony.Toolkit.DragAndDrop.Tests;

[TestClass]
public sealed class DropZoneCalculatorTests
{
	private static readonly DropItemDescriptor s_leaf = new(Key: "leaf", Depth: 2, IsContainer: false, IsExpanded: false)
	{
		HasParent = true,
		ParentKey = "parent",
	};

	private static readonly DropItemDescriptor s_closed = new(Key: "closed", Depth: 1, IsContainer: true, IsExpanded: false)
	{
		HasParent = true,
		ParentKey = "top",
	};

	private static readonly DropItemDescriptor s_open = new(Key: "open", Depth: 1, IsContainer: true, IsExpanded: true)
	{
		HasParent = true,
		ParentKey = "top",
	};

	private static DropHit At(double y) => new(ItemIndex: 4, Fraction: y, Offset: 20.0, SegmentIndex: -1);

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
		DropItemDescriptor topLeaf = new(Key: "file", Depth: 0, IsContainer: false, IsExpanded: false);

		DropPosition position = DropZoneCalculator.Resolve(At(0.5), topLeaf, DropZonePolicy.Sorted);

		Assert.IsTrue(position.IsRoot);
		Assert.IsTrue(position.IsBubbled);
	}

	[TestMethod]
	public void OverEmptySpace_TheDropGoesToTheRoot()
	{
		DropPosition position = DropZoneCalculator.Resolve(DropHit.None, item: null, DropZonePolicy.Reorderable);

		Assert.IsTrue(position.IsRoot);
		Assert.AreEqual(DropPlacementKind.Inside, position.Placement);
	}

	[TestMethod]
	public void TheSegmentOfACompactRow_IsKeptOnAnInsideDrop()
	{
		DropHit hit = new(ItemIndex: 4, Fraction: 0.5, Offset: 80.0, SegmentIndex: 1);

		DropPosition position = DropZoneCalculator.Resolve(hit, s_closed, DropZonePolicy.Sorted);

		Assert.AreEqual(1, position.SegmentIndex);
	}

	// A leaf at depth 2 that ends its parent (depth 1) and its grandparent (depth 0).
	private static readonly DropItemDescriptor s_lastLeaf = new(Key: "leaf", Depth: 2, IsContainer: false, IsExpanded: false)
	{
		HasParent = true,
		ParentKey = "parent",
		ClosedAncestors = [("parent", 1), ("grand", 0)],
	};

	private static DropHit AtLevel(double y, int level) =>
		new(ItemIndex: 4, Fraction: y, Offset: level * 16.0, SegmentIndex: -1, PointerLevel: level);

	[TestMethod]
	[DataRow(2, "leaf", 2)]
	[DataRow(3, "leaf", 2)]
	[DataRow(1, "parent", 1)]
	[DataRow(0, "grand", 0)]
	[DataRow(-1, "leaf", 2)]
	public void AfterTheLastChildOfANestedFolder_ThePointerLevelPicksTheFolderToLandBeside(int pointerLevel, string expectedKey, int expectedLevel)
	{
		DropPosition position = DropZoneCalculator.Resolve(AtLevel(0.9, pointerLevel), s_lastLeaf, DropZonePolicy.Reorderable);

		Assert.AreEqual(DropPlacementKind.After, position.Placement);
		Assert.AreEqual(expectedKey, position.TargetKey);
		Assert.AreEqual(expectedLevel, position.Level);
	}

	[TestMethod]
	public void AfterARowThatClosesOneFolder_ThePointerCannotReachFurtherOutThanThatFolder()
	{
		DropItemDescriptor closesOne = s_lastLeaf with { ClosedAncestors = [("parent", 1)] };

		DropPosition position = DropZoneCalculator.Resolve(AtLevel(0.9, level: 0), closesOne, DropZonePolicy.Reorderable);

		Assert.AreEqual("parent", position.TargetKey);
		Assert.AreEqual(1, position.Level);
	}

	[TestMethod]
	public void InTheUpperHalfOfTheRow_ThePointerLevelPicksNothing()
	{
		DropPosition position = DropZoneCalculator.Resolve(AtLevel(0.2, level: 0), s_lastLeaf, DropZonePolicy.Reorderable);

		Assert.AreEqual(DropPlacementKind.Before, position.Placement);
		Assert.AreEqual("leaf", position.TargetKey);
	}

	[TestMethod]
	public void AfterACollapsedContainerThatEndsItsParent_ThePointerLevelPicksTheParent()
	{
		DropItemDescriptor closedLast = s_closed with { ClosedAncestors = [("top", 0)] };

		DropPosition position = DropZoneCalculator.Resolve(AtLevel(0.9, level: 0), closedLast, DropZonePolicy.Reorderable);

		Assert.AreEqual(DropPlacementKind.After, position.Placement);
		Assert.AreEqual("top", position.TargetKey);
		Assert.AreEqual(0, position.Level);
	}

	[TestMethod]
	public void TheLowerBandOfAnExpandedContainer_StaysTheFirstChildWhateverThePointerLevel()
	{
		DropItemDescriptor expandedLast = s_open with { ClosedAncestors = [("top", 0)] };

		DropPosition position = DropZoneCalculator.Resolve(AtLevel(0.9, level: 0), expandedLast, DropZonePolicy.Reorderable);

		Assert.AreEqual(DropPlacementKind.FirstChild, position.Placement);
		Assert.AreEqual("open", position.TargetKey);
	}

	[TestMethod]
	public void ASortedTree_IgnoresThePointerLevel()
	{
		DropPosition position = DropZoneCalculator.Resolve(AtLevel(0.9, level: 0), s_lastLeaf, DropZonePolicy.Sorted);

		Assert.AreEqual(DropPlacementKind.Inside, position.Placement);
		Assert.AreEqual("parent", position.TargetKey);
		Assert.IsTrue(position.IsBubbled);
	}

	[TestMethod]
	public void AHitWithoutAMeasuredLevel_ReadsAsNone() =>
		Assert.AreEqual(-1, new DropHit(ItemIndex: 1, Fraction: 0.5, Offset: 0.0, SegmentIndex: -1).PointerLevel);
}
