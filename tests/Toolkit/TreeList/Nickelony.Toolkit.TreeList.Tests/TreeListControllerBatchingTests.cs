namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>
/// Pins how many times the controller tells a view to read the rows when a source changes a large tree, and how many labels a longer
/// filter text reads, which are the counts that a slow reload and a slow filter follow.
/// </summary>
[TestClass]
public sealed class TreeListControllerBatchingTests
{
	private const int RootCount = 500;
	private const int ChildrenPerRoot = 11;

	private static List<FakeNode> BuildRoots(string prefix = "root") =>
		[
			.. Enumerable
				.Range(0, RootCount)
				.Select(root =>
					TreeListTestHost.Folder(
						$"{prefix}{root}",
						[.. Enumerable.Range(0, ChildrenPerRoot).Select(child => TreeListTestHost.File($"r{root}-c{child}.cs"))]
					)
				),
		];

	private static async Task ExpandAllAsync(TreeListTestHost host)
	{
		foreach (FakeNode root in host.Roots.ToList())
			await host.Controller.ExpandAsync(root.Name);
	}

	[TestMethod]
	public async Task AResetOfExpandedRoots_TellsTheViewOnce_WhateverTheNumberOfNodesItReloads()
	{
		using var host = new TreeListTestHost(BuildRoots());

		await ExpandAllAsync(host);

		host.Roots.Clear();
		host.Roots.AddRange(BuildRoots());

		int before = host.StateChangedCount;
		int version = host.Controller.Version;

		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

		Assert.AreEqual(RootCount * (ChildrenPerRoot + 1), host.Controller.RowCount);
		Assert.AreEqual(1, host.StateChangedCount - before);
		Assert.AreEqual(version + 1, host.Controller.Version);
	}

	[TestMethod]
	public async Task AResetThatBringsBackExpandedRoots_ExpandsThemAndTellsTheViewOnce()
	{
		using var host = new TreeListTestHost(BuildRoots());

		await ExpandAllAsync(host);

		// The roots leave and come back, so their nodes are new and the expand state of their keys expands them again.
		List<FakeNode> roots = [.. host.Roots];

		host.Roots.Clear();
		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

		host.Roots.AddRange(roots);

		int before = host.StateChangedCount;

		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

		Assert.AreEqual(RootCount * (ChildrenPerRoot + 1), host.Controller.RowCount);
		Assert.AreEqual(1, host.StateChangedCount - before);
	}

	[TestMethod]
	public async Task AnInvalidatedFolder_TellsTheViewOnce_AndTheRowsAreReadyWhenItDoes()
	{
		using var host = new TreeListTestHost(BuildRoots());

		await ExpandAllAsync(host);

		host.Roots[3].Children.Add(TreeListTestHost.File("added.cs"));

		int before = host.StateChangedCount;
		int rowsWhenTold = -1;

		host.Controller.StateChanged += (_, _) => rowsWhenTold = host.Controller.RowCount;

		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>("root3"));

		Assert.AreEqual(1, host.StateChangedCount - before);
		Assert.AreEqual((RootCount * (ChildrenPerRoot + 1)) + 1, rowsWhenTold);
	}

	[TestMethod]
	public async Task ASourceChangeThatChangesNothing_StillTellsTheViewOnce()
	{
		using var host = new TreeListTestHost(BuildRoots());

		await ExpandAllAsync(host);

		int before = host.StateChangedCount;

		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

		Assert.AreEqual(1, host.StateChangedCount - before);
	}

	[TestMethod]
	public void ARowsReadDuringAReset_SeesTheFilterOfTheNewTree()
	{
		using var host = new TreeListTestHost(BuildRoots());

		host.Controller.SetFilterText("r499-c10");

		Assert.AreSequenceEqual(["root499", "  r499-c10.cs"], host.Layout());

		host.Roots[499].Children.RemoveAt(10);
		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

		Assert.IsEmpty(host.Layout());
	}
}
