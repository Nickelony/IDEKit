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
	public async Task RevealAsync_OfAKeyAlone_ReadsTheAncestorsFromTheSource_AndEndsWhenTheRowShows()
	{
		FakeNode[] roots =
		[
			TreeListTestHost.Folder("a", TreeListTestHost.Folder("b", TreeListTestHost.File("c.txt"), TreeListTestHost.File("d.txt"))),
			TreeListTestHost.File("z"),
		];

		using TreeListController<FakeNode, string> controller = Create(roots);

		int row = await controller.RevealAsync("c.txt");

		Assert.AreEqual(2, row);
		Assert.AreSequenceEqual(["a", "b", "c.txt", "d.txt", "z"], [.. controller.GetRows(0, 10).Select(item => item.Descriptor.Label)]);
		Assert.IsTrue(controller.GetRows(2, 1)[0].IsSelected);
		Assert.AreEqual(1, controller.SelectedCount);
	}

	[TestMethod]
	public async Task RevealAsync_OfAKeyAlone_GivesTheSameRowAsTheFormThatTakesTheAncestors()
	{
		FakeNode[] roots = [TreeListTestHost.Folder("a", TreeListTestHost.Folder("b", TreeListTestHost.File("c.txt"))), TreeListTestHost.File("z")];

		using TreeListController<FakeNode, string> alone = Create(roots);
		using TreeListController<FakeNode, string> given = Create(roots);

		Assert.AreEqual(await given.RevealAsync(["a", "b"], "c.txt"), await alone.RevealAsync("c.txt"));
	}

	[TestMethod]
	public async Task RevealAsync_OfAKeyAlone_WithACanceledToken_ThrowsAndSelectsNothing()
	{
		using TreeListController<FakeNode, string> controller = Create([TreeListTestHost.Folder("a", TreeListTestHost.File("c.txt"))]);

		await Assert.ThrowsAsync<OperationCanceledException>(() => controller.RevealAsync("c.txt", new CancellationToken(canceled: true)));

		Assert.AreEqual(0, controller.SelectedCount);
	}

	[TestMethod]
	public void RevealAsync_OfAKeyAlone_ThrowsWhenTheSourceNamesNoAncestors_AndSelectsNothing()
	{
		FakeNode[] roots = [TreeListTestHost.Folder("a", TreeListTestHost.File("c.txt"))];

		DelegateTreeListSource<FakeNode, string> source = new(
			getKey: node => node.Name,
			getRoots: () => roots,
			getChildren: node => node.Children,
			keyComparer: StringComparer.Ordinal
		);

		using var controller = new TreeListController<FakeNode, string>(
			source,
			new TreeListControllerHooks<FakeNode> { DescribeItem = node => new TreeListItemDescriptor(node.Name) }
		);

		_ = Assert.Throws<InvalidOperationException>(() => controller.RevealAsync("c.txt"));
		_ = Assert.Throws<ArgumentNullException>(() => controller.RevealAsync(null!));

		Assert.AreEqual(0, controller.SelectedCount);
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
