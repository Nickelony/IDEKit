namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListControllerDecorationTests
{
	private static readonly TreeListDecoration s_modified = new()
	{
		Kind = TreeListDecorationKind.Dimmed,
		Badge = "M",
		Tooltip = "Modified",
		PropagateKindToAncestors = true,
	};

	private readonly FakeDecorationSource _source = new();
	private readonly List<Exception> _faults = [];

	private int _childReads;

	private TreeListController<FakeNode, string> Create(
		FakeNode[] roots,
		Func<FakeNode, TreeListItemDescriptor>? describe = null,
		bool withDecorations = true
	)
	{
		DelegateTreeListSource<FakeNode, string> inner = new(
			getKey: node => node.Name,
			getRoots: () => roots,

			getChildren: node =>
			{
				_childReads++;
				return node.Children;
			},

			keyComparer: StringComparer.Ordinal
		);

		return new TreeListController<FakeNode, string>(
			source: new FakeAncestorSource(inner, roots),
			hooks: new TreeListControllerHooks<FakeNode> { DescribeItem = describe ?? (node => new TreeListItemDescriptor(node.Name)) },
			decorations: withDecorations ? _source : null,
			reportFault: _faults.Add
		);
	}

	private static TreeListRow RowOf(TreeListController<FakeNode, string> controller, string label) =>
		controller.GetRows(0, controller.RowCount).Single(row => row.Descriptor.Label == label);

	private static FakeNode[] Tree()
	{
		return
		[
			TreeListTestHost.Folder("a", TreeListTestHost.Folder("b", TreeListTestHost.File("c.txt"), TreeListTestHost.File("d.txt"))),
			TreeListTestHost.File("z"),
		];
	}

	[TestMethod]
	public void ADecorationOfTheItem_ReachesTheRowWithNoSource()
	{
		using TreeListController<FakeNode, string> controller = Create(
			Tree(),
			node => new TreeListItemDescriptor(node.Name) { Decoration = node.Name == "z" ? TreeListDecoration.Dimmed : null },
			withDecorations: false
		);

		Assert.AreEqual(TreeListDecoration.Dimmed, RowOf(controller, "z").Decoration);
		Assert.IsNull(RowOf(controller, "a").Decoration);
	}

	[TestMethod]
	public void TheDecorationOfTheSource_ReplacesTheOneOfTheItem()
	{
		_source.Set("z", new TreeListDecoration { Badge = "U", Tooltip = "Untracked" });

		using TreeListController<FakeNode, string> controller = Create(
			Tree(),
			node => new TreeListItemDescriptor(node.Name) { Decoration = TreeListDecoration.Dimmed }
		);

		TreeListDecoration? decoration = RowOf(controller, "z").Decoration;

		Assert.AreEqual(TreeListDecorationKind.None, decoration?.Kind);
		Assert.AreEqual("U", decoration?.Badge);
		Assert.AreEqual("Untracked", decoration?.Tooltip);
		Assert.AreEqual(TreeListDecoration.Dimmed, RowOf(controller, "a").Decoration);
	}

	[TestMethod]
	public async Task AChangeOfTheSource_RepaintsTheRowsAndReloadsNoFolder()
	{
		using TreeListController<FakeNode, string> controller = Create(Tree());

		_ = controller.ExpandAsync("a");

		int raised = 0;
		int version = controller.Version;
		int reads = _childReads;

		controller.StateChanged += (_, _) => raised++;

		Assert.IsNull(RowOf(controller, "a").Decoration);

		_source.Set("a", TreeListDecoration.Dimmed);

		Assert.AreEqual(TreeListDecoration.Dimmed, RowOf(controller, "a").Decoration, "A read sees the change before the view is told.");

		await Task.Yield();

		Assert.AreEqual(1, raised);
		Assert.IsGreaterThan(version, controller.Version);
		Assert.AreEqual(reads, _childReads);
		Assert.AreEqual(TreeListDecoration.Dimmed, RowOf(controller, "a").Decoration);

		_source.Set("a", null);

		Assert.IsNull(RowOf(controller, "a").Decoration);
		Assert.IsEmpty(_faults);
	}

	[TestMethod]
	public async Task ABurstOfChangesOfTheSource_TellsTheViewOnce_AndTheNextBurstOnceMore()
	{
		using TreeListController<FakeNode, string> controller = Create(Tree());

		int raised = 0;

		controller.StateChanged += (_, _) => raised++;

		for (int index = 0; index < 20; index++)
			_source.Set("a", index % 2 == 0 ? TreeListDecoration.Dimmed : s_modified);

		Assert.AreEqual(0, raised, "The view is told after the turn that raised the changes.");

		await Task.Yield();

		Assert.AreEqual(1, raised);

		_source.Set("a", null);
		_source.Set("b", s_modified);

		await Task.Yield();

		Assert.AreEqual(2, raised);
	}

	[TestMethod]
	public async Task ADecorationChange_ThatAnotherPublishAlreadyTold_IsNotToldAgain()
	{
		using TreeListController<FakeNode, string> controller = Create(Tree());

		int raised = 0;

		controller.StateChanged += (_, _) => raised++;

		_source.Set("a", TreeListDecoration.Dimmed);
		controller.SelectRow(0, InputModifiers.None);

		Assert.AreEqual(1, raised, "The selection told the view, with the new decoration in the rows it reads.");

		await Task.Yield();

		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public async Task APropagatingDecoration_GivesTheFoldersAboveItsKindButNotItsBadgeOrTooltip()
	{
		_source.Set("c.txt", s_modified);

		using TreeListController<FakeNode, string> controller = Create(Tree());

		await controller.ExpandAsync("a");
		await controller.ExpandAsync("b");

		TreeListDecoration? folder = RowOf(controller, "a").Decoration;

		Assert.AreEqual(TreeListDecorationKind.Dimmed, folder?.Kind);
		Assert.IsNull(folder?.Badge);
		Assert.IsNull(folder?.Tooltip);
		Assert.AreEqual(TreeListDecorationKind.Dimmed, RowOf(controller, "b").Decoration?.Kind);
		Assert.AreEqual(s_modified, RowOf(controller, "c.txt").Decoration);
		Assert.IsNull(RowOf(controller, "d.txt").Decoration);
		Assert.IsNull(RowOf(controller, "z").Decoration);
	}

	[TestMethod]
	public async Task ADecorationThatDoesNotPropagate_LeavesTheFoldersAlone()
	{
		_source.Set("c.txt", s_modified with { PropagateKindToAncestors = false });

		using TreeListController<FakeNode, string> controller = Create(Tree());

		await controller.ExpandAsync("a");

		Assert.IsNull(RowOf(controller, "a").Decoration);
	}

	[TestMethod]
	public async Task ADecorationWhoseKindIsNone_PropagatesNothingEvenWithTheFlagSet()
	{
		_source.Set("c.txt", s_modified with { Kind = TreeListDecorationKind.None });

		using TreeListController<FakeNode, string> controller = Create(Tree());

		await controller.ExpandAsync("a");
		await controller.ExpandAsync("b");

		Assert.IsNull(RowOf(controller, "a").Decoration);
		Assert.IsNull(RowOf(controller, "b").Decoration);
		Assert.AreEqual("M", RowOf(controller, "c.txt").Decoration?.Badge, "The item keeps its own badge.");
	}

	[TestMethod]
	public async Task AFolderWithADecorationOfItsOwn_KeepsItWhateverIsBelow()
	{
		_source.Set("c.txt", s_modified);

		using TreeListController<FakeNode, string> controller = Create(
			Tree(),
			node => new TreeListItemDescriptor(node.Name) { Decoration = node.Name == "a" ? new TreeListDecoration { Badge = "own" } : null }
		);

		await controller.ExpandAsync("a");

		Assert.AreEqual("own", RowOf(controller, "a").Decoration?.Badge);
		Assert.AreEqual(TreeListDecorationKind.None, RowOf(controller, "a").Decoration?.Kind);
	}

	[TestMethod]
	public void APropagationThatTheSourceDropped_NoLongerReachesTheFolders()
	{
		_source.Set("c.txt", s_modified);

		using TreeListController<FakeNode, string> controller = Create(Tree());

		Assert.AreEqual(TreeListDecorationKind.Dimmed, RowOf(controller, "a").Decoration?.Kind);

		_source.Set("c.txt", null);

		Assert.IsNull(RowOf(controller, "a").Decoration);
	}

	[TestMethod]
	public void ADisposedController_LetsGoOfTheSource()
	{
		TreeListController<FakeNode, string> controller = Create(Tree());

		Assert.AreEqual(1, _source.HandlerCount);

		controller.Dispose();

		Assert.AreEqual(0, _source.HandlerCount);
	}
}
