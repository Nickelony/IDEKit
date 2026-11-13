namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>
/// An item that survives a reload of its parent keeps its node, and when the source holds its children in memory, the new item carries them.
/// </summary>
[TestClass]
public sealed class TreeListControllerSurvivorTests
{
	private static TreeListTestHost CreateHost()
	{
		return new(
			[
				TreeListTestHost.Folder("a", TreeListTestHost.File("x"), TreeListTestHost.File("y")),
				TreeListTestHost.Folder("b", TreeListTestHost.Folder("c", TreeListTestHost.File("deep"))),
				TreeListTestHost.File("z"),
			]
		);
	}

	[TestMethod]
	public async Task AReloadOfTheParent_GivesAnExpandedSurvivorItsNewChildren()
	{
		using TreeListTestHost host = CreateHost();

		await host.Controller.ExpandAsync("a");

		host.Roots[0].Children.Add(TreeListTestHost.File("w"));
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		CollectionAssert.AreEqual(new[] { "a", "  x", "  y", "  w", "b", "z" }, host.Layout());
	}

	[TestMethod]
	public async Task AReloadOfTheParent_GivesACollapsedSurvivorThatWasLoadedItsNewChildren()
	{
		using TreeListTestHost host = CreateHost();

		await host.Controller.ExpandAsync("a");
		host.Controller.Collapse("a");

		host.Roots[0].Children.Add(TreeListTestHost.File("w"));
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		await host.Controller.ExpandAsync("a");

		CollectionAssert.AreEqual(new[] { "a", "  x", "  y", "  w", "b", "z" }, host.Layout());
	}

	[TestMethod]
	public async Task AReloadOfTheParent_KeepsTheExpandedDescendantsOfASurvivor()
	{
		using TreeListTestHost host = CreateHost();

		await host.Controller.ExpandAsync("b");
		await host.Controller.ExpandAsync("c");

		host.Roots[1].Children[0].Children.Add(TreeListTestHost.File("more"));
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		CollectionAssert.AreEqual(new[] { "a", "b", "  c", "    deep", "    more", "z" }, host.Layout());
	}

	[TestMethod]
	public async Task ASurvivorThatLosesItsChildren_StopsBeingExpandable()
	{
		using TreeListTestHost host = CreateHost();

		await host.Controller.ExpandAsync("a");

		host.Roots[0].Children.Clear();
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		CollectionAssert.AreEqual(new[] { "a", "b", "z" }, host.Layout());
		Assert.IsFalse(host.Controller.GetRows(0, 1)[0].IsExpandable);
	}

	[TestMethod]
	public async Task ASurvivorThatLostItsChildren_ShowsOnlyTheNewOnesWhenItGainsSome()
	{
		using TreeListTestHost host = CreateHost();

		await host.Controller.ExpandAsync("a");

		host.Roots[0].Children.Clear();
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		host.Roots[0].Children.Add(TreeListTestHost.File("n"));
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		await host.Controller.ExpandAsync("a");

		CollectionAssert.AreEqual(new[] { "a", "  n", "b", "z" }, host.Layout());
	}

	[TestMethod]
	public async Task AnItemThatMovesUnderASurvivor_KeepsItsSelection()
	{
		using TreeListTestHost host = CreateHost();

		await host.Controller.ExpandAsync("a");
		host.Controller.SelectKeys(["z"]);

		FakeNode moved = host.Roots[2];

		host.Roots.RemoveAt(2);
		host.Roots[0].Children.Add(moved);
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		CollectionAssert.AreEqual(new[] { "a", "  x", "  y", "  z", "b" }, host.Layout());
		CollectionAssert.AreEqual(new[] { "z" }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public async Task AnItemThatLeavesASurvivor_KeepsItsSelection()
	{
		using TreeListTestHost host = CreateHost();

		await host.Controller.ExpandAsync("a");
		host.Controller.SelectKeys(["y"]);

		FakeNode moved = host.Roots[0].Children[1];

		host.Roots[0].Children.RemoveAt(1);
		host.Roots.Add(moved);
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		CollectionAssert.AreEqual(new[] { "a", "  x", "b", "z", "y" }, host.Layout());
		CollectionAssert.AreEqual(new[] { "y" }, host.Controller.SelectedKeys.ToArray());
	}
}
