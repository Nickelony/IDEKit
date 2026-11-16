namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListControllerRevealTests
{
	private static TreeListController<FakeNode, string> Create(FakeNode[] roots)
	{
		DelegateTreeListSource<FakeNode, string> inner = new(
			getKey: node => node.Name,
			getRoots: () => roots,
			getChildren: node => node.Children,
			keyComparer: StringComparer.Ordinal
		);

		return new TreeListController<FakeNode, string>(
			new FakeAncestorSource(inner, roots),
			new TreeListControllerHooks<FakeNode> { DescribeItem = node => new TreeListItemDescriptor(node.Name) }
		);
	}

	[TestMethod]
	public void SelectKeys_OfAnItemInCollapsedFolders_ExpandsTheAncestorsSoTheRowShows()
	{
		FakeNode[] roots =
		[
			TreeListTestHost.Folder("a", TreeListTestHost.Folder("b", TreeListTestHost.File("c.txt"), TreeListTestHost.File("d.txt"))),
			TreeListTestHost.File("z"),
		];

		using TreeListController<FakeNode, string> controller = Create(roots);

		controller.SelectKeys(["c.txt"]);

		Assert.AreSequenceEqual(["a", "b", "c.txt", "d.txt", "z"], [.. controller.GetRows(0, 10).Select(row => row.Descriptor.Label)]);

		Assert.AreEqual(2, controller.FindRowIndex("c.txt"));
		Assert.IsTrue(controller.GetRows(2, 1)[0].IsSelected);
	}

	[TestMethod]
	public void SelectKeys_OfAnItemThatIsAlreadyShown_ExpandsNothing()
	{
		FakeNode[] roots = [TreeListTestHost.Folder("a", TreeListTestHost.File("c.txt")), TreeListTestHost.File("z")];
		using TreeListController<FakeNode, string> controller = Create(roots);

		controller.SelectKeys(["z"]);

		Assert.AreEqual(2, controller.RowCount);
	}
}
