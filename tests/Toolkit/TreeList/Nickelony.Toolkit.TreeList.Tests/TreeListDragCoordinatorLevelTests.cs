namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListDragCoordinatorLevelTests
{
	private const TransferEffects Both = TransferEffects.Move | TransferEffects.Copy;

	private static readonly TreeListDragCoordinatorOptions s_reorderable = TreeListDragCoordinatorOptions.Default with
	{
		ZonePolicy = DropZonePolicy.Reorderable,
	};

	private readonly ScriptedDragPolicy _policy = new();

	// Rows: top(0), mid(1), leaf(2), other(3). The leaf is the last child of mid, and mid is the last child of top.
	private static async Task<TreeListTestHost> CreateHostAsync()
	{
		TreeListTestHost host = new([
			TreeListTestHost.Folder("top", TreeListTestHost.Folder("mid", TreeListTestHost.File("leaf"))),
			TreeListTestHost.File("other"),
		]);

		await host.Controller.ExpandSubtreeAsync("top");
		return host;
	}

	private TreeListDragCoordinator<FakeNode, string> CreateCoordinator(TreeListTestHost host, TreeListDragCoordinatorOptions options) =>
		new(controller: host.Controller, hub: new DragHub(), sourcePolicy: _policy, dropPolicy: _policy, options);

	private static DragPayload ExternalFiles() => new DragHub().ReadPayload(null, ["x"], null);

	private static TransferEffects Over(TreeListDragCoordinator<FakeNode, string> coordinator, int row, double y, int level)
	{
		return coordinator.HandleDragOver(
			payload: ExternalFiles(),
			hit: new DropHit(ItemIndex: row, Fraction: y, Offset: level * 16.0, SegmentIndex: -1, PointerLevel: level),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);
	}

	[TestMethod]
	public async Task ADropBelowTheLastChildOfANestedFolder_LandsBesideTheFolderUnderThePointer()
	{
		using TreeListTestHost host = await CreateHostAsync();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host, s_reorderable);

		_ = Over(coordinator, row: 2, y: 0.9, level: 2);

		Assert.AreEqual("leaf", _policy.Decided[^1].Position.TargetKey);
		Assert.AreEqual(DropPlacementKind.After, _policy.Decided[^1].Position.Placement);
		Assert.AreEqual(2, _policy.Decided[^1].Position.Level);

		_ = Over(coordinator, row: 2, y: 0.9, level: 1);

		Assert.AreEqual("mid", _policy.Decided[^1].Position.TargetKey);
		Assert.AreEqual(DropPlacementKind.After, _policy.Decided[^1].Position.Placement);
		Assert.AreEqual(1, _policy.Decided[^1].Position.Level);

		_ = Over(coordinator, row: 2, y: 0.9, level: 0);

		Assert.AreEqual("top", _policy.Decided[^1].Position.TargetKey);
		Assert.AreEqual(0, _policy.Decided[^1].Position.Level);
	}

	[TestMethod]
	public async Task TheLineBesideAnExpandedFolder_SitsBelowTheLastRowOfItsSubtreeAtTheLevelOfTheFolder()
	{
		using TreeListTestHost host = await CreateHostAsync();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host, s_reorderable);

		_ = Over(coordinator, row: 2, y: 0.9, level: 1);

		Assert.AreEqual(DropIndicatorKind.Line, coordinator.State.Indicator);
		Assert.AreEqual(2, coordinator.State.IndicatorIndex);
		Assert.IsTrue(coordinator.State.IsIndicatorBelow);
		Assert.AreEqual(1, coordinator.State.IndicatorLevel);

		_ = Over(coordinator, row: 2, y: 0.9, level: 0);

		Assert.AreEqual(2, coordinator.State.IndicatorIndex);
		Assert.AreEqual(0, coordinator.State.IndicatorLevel);
	}

	[TestMethod]
	public async Task APointerRightOfTheLabel_OrWithoutALevel_KeepsTheDropAtTheDepthOfTheRow()
	{
		using TreeListTestHost host = await CreateHostAsync();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host, s_reorderable);

		_ = Over(coordinator, row: 2, y: 0.9, level: 7);

		Assert.AreEqual("leaf", _policy.Decided[^1].Position.TargetKey);

		_ = coordinator.HandleDragOver(
			payload: ExternalFiles(),
			hit: new DropHit(ItemIndex: 2, Fraction: 0.9, Offset: 0.0, SegmentIndex: -1),
			modifiers: InputModifiers.None,
			allowedEffects: Both,
			pointerY: 100.0,
			viewportHeight: 400.0
		);

		Assert.AreEqual("leaf", _policy.Decided[^1].Position.TargetKey);
		Assert.AreEqual(2, _policy.Decided[^1].Position.Level);
	}

	[TestMethod]
	public async Task AFolderThatIsNotClosedByTheRow_IsNeverChosen()
	{
		using TreeListTestHost host = await CreateHostAsync();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host, s_reorderable);

		// Row 3 is a top-level file after the folder: nothing is left of it to land beside.
		_ = Over(coordinator, row: 3, y: 0.9, level: 0);

		Assert.AreEqual("other", _policy.Decided[^1].Position.TargetKey);
		Assert.AreEqual(DropPlacementKind.After, _policy.Decided[^1].Position.Placement);
	}

	[TestMethod]
	public async Task ASortedTree_IgnoresTheLevelOfThePointer()
	{
		using TreeListTestHost host = await CreateHostAsync();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host, TreeListDragCoordinatorOptions.Default);

		_ = Over(coordinator, row: 2, y: 0.9, level: 0);

		Assert.AreEqual("mid", _policy.Decided[^1].Position.TargetKey);
		Assert.AreEqual(DropPlacementKind.Inside, _policy.Decided[^1].Position.Placement);
		Assert.IsTrue(_policy.Decided[^1].Position.IsBubbled);
	}

	[TestMethod]
	public async Task TheDescriptorOfTheLayout_NeverFillsTheEndingAncestors_WhichOnlyTheOwnZoneResolutionAsksFor()
	{
		using TreeListTestHost host = await CreateHostAsync();
		using TreeListDragCoordinator<FakeNode, string> coordinator = CreateCoordinator(host, s_reorderable);

		DropItemDescriptor? leaf = ((IDropTargetLayout)coordinator).GetDescriptor(2);

		Assert.IsNotNull(leaf);
		Assert.AreEqual("leaf", leaf.Key);
		Assert.IsEmpty(leaf.EndingAncestors, "The leaf ends the subtrees of two folders, and the layout member leaves them out.");
		Assert.IsNull(((IDropTargetLayout)coordinator).GetDescriptor(99));

		_ = Over(coordinator, row: 2, y: 0.9, level: 1);

		Assert.AreEqual("mid", _policy.Decided[^1].Position.TargetKey, "The zone resolution of the coordinator still reads them.");
	}

	[TestMethod]
	public async Task TheEndingAncestorsOfARow_AreTheFoldersWhoseSubtreeItEnds()
	{
		using TreeListTestHost host = await CreateHostAsync();

		Assert.AreSequenceEqual(["mid", "top"], [.. host.Controller.GetEndingAncestors(2).Select(ancestor => (string)ancestor.Key)]);
		Assert.AreSequenceEqual([1, 0], [.. host.Controller.GetEndingAncestors(2).Select(ancestor => ancestor.Depth)]);

		// The folder with children, and the file below the folder, end no subtree of an ancestor.
		Assert.IsEmpty(host.Controller.GetEndingAncestors(0));
		Assert.IsEmpty(host.Controller.GetEndingAncestors(1));
		Assert.IsEmpty(host.Controller.GetEndingAncestors(3));
	}

	[TestMethod]
	public async Task TheEndingAncestorsOfARowThatIsNotLast_StopAtTheFolderThatContinues()
	{
		using TreeListTestHost host = new([
			TreeListTestHost.Folder("a", TreeListTestHost.Folder("b", TreeListTestHost.File("c")), TreeListTestHost.File("d")),
		]);

		await host.Controller.ExpandSubtreeAsync("a");

		// Rows: a(0), b(1), c(2), d(3). Row c ends b but not a, because d follows in a.
		Assert.AreSequenceEqual(["b"], [.. host.Controller.GetEndingAncestors(2).Select(ancestor => (string)ancestor.Key)]);
		Assert.AreSequenceEqual(["a"], [.. host.Controller.GetEndingAncestors(3).Select(ancestor => (string)ancestor.Key)]);
	}
}
