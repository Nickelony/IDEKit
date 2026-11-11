namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListControllerExpansionTests
{
	private static TreeListTestHost CreateHost()
	{
		return new(
			[
				TreeListTestHost.Folder("src", TreeListTestHost.Folder("lib", TreeListTestHost.File("a.cs"), TreeListTestHost.File("b.cs")), TreeListTestHost.File("main.cs")),
				TreeListTestHost.Folder("docs", TreeListTestHost.File("readme.md")),
				TreeListTestHost.File("license"),
			]
		);
	}

	[TestMethod]
	public void NewController_ShowsTheRootsCollapsed()
	{
		using TreeListTestHost host = CreateHost();
		CollectionAssert.AreEqual(new[] { "src", "docs", "license" }, host.Labels());
	}

	[TestMethod]
	public async Task ExpandAsync_ShowsTheChildrenBelowTheItem()
	{
		using TreeListTestHost host = CreateHost();

		await host.Controller.ExpandAsync("src");

		CollectionAssert.AreEqual(new[] { "src", "  lib", "  main.cs", "docs", "license" }, host.Layout());
	}

	[TestMethod]
	public async Task ExpandAsync_OfANestedItem_CountsAllRows()
	{
		using TreeListTestHost host = CreateHost();

		await host.Controller.ExpandAsync("src");
		await host.Controller.ExpandAsync("lib");

		Assert.AreEqual(7, host.Controller.RowCount);
		Assert.AreEqual("b.cs", host.Controller.GetRowSnapshot(3)?.Item.Name);
		Assert.AreEqual(3, host.Controller.FindRowIndex("b.cs"));
	}

	[TestMethod]
	public async Task Collapse_HidesTheChildrenButKeepsTheirExpandState()
	{
		using TreeListTestHost host = CreateHost();

		await host.Controller.ExpandAsync("src");
		await host.Controller.ExpandAsync("lib");

		host.Controller.Collapse("src");

		CollectionAssert.AreEqual(new[] { "src", "docs", "license" }, host.Labels());

		await host.Controller.ExpandAsync("src");

		Assert.AreEqual(7, host.Controller.RowCount);
	}

	[TestMethod]
	public void ToggleRow_ExpandsAndCollapses()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.ToggleRow(0);
		Assert.AreEqual(5, host.Controller.RowCount);

		host.Controller.ToggleRow(0);
		Assert.AreEqual(3, host.Controller.RowCount);
	}

	[TestMethod]
	public void ToggleRow_OfALeaf_ChangesNothing()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.ToggleRow(2);

		Assert.AreEqual(3, host.Controller.RowCount);
	}

	[TestMethod]
	public async Task ExpandSubtreeAsync_ExpandsEveryLevel()
	{
		using TreeListTestHost host = CreateHost();

		await host.Controller.ExpandSubtreeAsync("src");

		Assert.AreEqual(7, host.Controller.RowCount);
	}

	[TestMethod]
	public async Task Invalidated_KeepsTheExpandStateOfTheItemsThatSurvive()
	{
		using TreeListTestHost host = CreateHost();

		await host.Controller.ExpandAsync("src");
		await host.Controller.ExpandAsync("lib");

		host.Roots[0].Children.Add(TreeListTestHost.File("new.cs"));

		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>("src"));

		CollectionAssert.AreEqual(new[] { "src", "  lib", "    a.cs", "    b.cs", "  main.cs", "  new.cs", "docs", "license" }, host.Layout());
	}

	[TestMethod]
	public async Task Invalidated_OfACollapsedItem_LoadsFreshChildrenOnTheNextExpand()
	{
		using TreeListTestHost host = CreateHost();
		await host.Controller.ExpandAsync("src");
		host.Controller.Collapse("src");
		host.Roots[0].Children.RemoveAll(node => node.Name == "main.cs");

		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>("src"));
		await host.Controller.ExpandAsync("src");

		CollectionAssert.AreEqual(new[] { "src", "  lib", "docs", "license" }, host.Layout());
	}

	[TestMethod]
	public async Task Replaced_MovesTheExpandStateAndTheSelectionToTheNewKey()
	{
		using TreeListTestHost host = CreateHost();
		await host.Controller.ExpandAsync("src");
		host.Controller.SelectKeys(["src"]);

		host.Roots[0].Name = "source";
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>("src", "source"));

		CollectionAssert.AreEqual(new[] { "source", "  lib", "  main.cs", "docs", "license" }, host.Layout());
		CollectionAssert.AreEqual(new[] { "source" }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public void Reset_ReloadsTheRoots()
	{
		using TreeListTestHost host = CreateHost();
		host.Roots.Add(TreeListTestHost.File("new"));

		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		CollectionAssert.AreEqual(new[] { "src", "docs", "license", "new" }, host.Labels());
	}

	[TestMethod]
	public void ASortComparison_OrdersTheChildrenAndKeepsEqualItemsInSourceOrder()
	{
		using TreeListTestHost host = new(
			[TreeListTestHost.File("b"), TreeListTestHost.File("a"), TreeListTestHost.File("c")],
			sort: (left, right) => string.CompareOrdinal(left.Name, right.Name)
		);

		CollectionAssert.AreEqual(new[] { "a", "b", "c" }, host.Labels());
	}

	[TestMethod]
	public void AFlatList_IsATreeWithoutChildren()
	{
		using TreeListTestHost host = new([TreeListTestHost.File("a"), TreeListTestHost.File("b")]);

		Assert.AreEqual(2, host.Controller.RowCount);
		Assert.IsFalse(host.Controller.GetRows(0, 2).Any(row => row.IsExpandable));
	}

	[TestMethod]
	public void GetRows_OfAWindow_ReturnsOnlyThatWindow()
	{
		using TreeListTestHost host = CreateHost();

		IReadOnlyList<TreeListRow> rows = host.Controller.GetRows(1, 5);

		Assert.AreEqual(2, rows.Count);
		Assert.AreEqual(1, rows[0].Index);
		Assert.AreEqual("docs", rows[0].Descriptor.Label);
	}

	[TestMethod]
	public void GetRowSnapshot_DescribesTheItemRowWithItsParent()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.ToggleRow(0);

		TreeListRowSnapshot<FakeNode, string>? snapshot = host.Controller.GetRowSnapshot(1);

		Assert.AreEqual("lib", snapshot?.Key);
		Assert.AreEqual("src", snapshot?.ParentKey);
		Assert.IsTrue(snapshot?.HasParent);
		Assert.AreEqual(1, snapshot?.Depth);
		Assert.IsTrue(snapshot?.IsContainer);
		Assert.IsNull(host.Controller.GetRowSnapshot(99));
	}

	[TestMethod]
	public void TheController_ServesAnAdapterThroughTheNonGenericContract()
	{
		using TreeListTestHost host = CreateHost();
		ITreeListController adapter = host.Controller;

		adapter.ToggleRow(0);
		adapter.SelectRow(1, InputModifiers.None);

		Assert.AreEqual(5, adapter.RowCount);
		Assert.AreEqual(1, adapter.FocusIndex);
		Assert.AreEqual(1, adapter.SelectedCount);
		Assert.IsNull(adapter.Edit);
		Assert.IsTrue(adapter.HandleKey(TreeListKeyKind.Down, InputModifiers.None, 10));
	}

	[TestMethod]
	public void StateChanged_IsRaisedWhenARowExpands()
	{
		using TreeListTestHost host = CreateHost();
		int before = host.StateChangedCount;

		host.Controller.ToggleRow(0);

		Assert.IsGreaterThan(before, host.StateChangedCount);
		Assert.IsGreaterThan(0, host.Controller.Version);
	}

	[TestMethod]
	public async Task ARandomSequenceOfOperations_MatchesAnAlwaysRebuiltReference()
	{
		FakeNode[] roots = [.. Enumerable.Range(0, 6).Select(index => BuildFolder($"r{index}", 3))];
		using TreeListTestHost host = new(roots);
		Random random = new(11);

		for (int step = 0; step < 300; step++)
		{
			string[] labels = host.Labels();
			string label = labels[random.Next(labels.Length)];
			TreeListRow row = host.Controller.GetRows(Array.IndexOf(labels, label), 1)[0];

			if (random.Next(5) == 0 && row.IsExpandable)
			{
				if (row.IsExpanded)
					host.Controller.Collapse(label);
				else
					await host.Controller.ExpandAsync(label);
			}
			else if (row.IsExpandable)
			{
				host.Controller.ToggleRow(row.Index);
			}

			Assert.AreEqual(Reference(host.Roots, host.Controller).Count, host.Controller.RowCount, $"step {step}");
			CollectionAssert.AreEqual(Reference(host.Roots, host.Controller), host.Labels(), $"step {step}");
		}
	}

	[TestMethod]
	public async Task AReplacedKeyWithAKeyMap_KeepsTheExpandedAndSelectedItemsBelowIt()
	{
		FakeNode inner = TreeListTestHost.Folder("R/s/t", TreeListTestHost.File("R/s/t/f"));
		FakeNode middle = TreeListTestHost.Folder("R/s", inner);

		using TreeListTestHost host = new([TreeListTestHost.Folder("R", middle), TreeListTestHost.File("Z")]);

		await host.Controller.ExpandAsync("R");
		await host.Controller.ExpandAsync("R/s");
		await host.Controller.ExpandAsync("R/s/t");

		host.Controller.SelectKeys(["R/s/t/f"]);

		// The folder is renamed, and the keys of everything below it follow its path.
		middle.Name = "R/q";
		inner.Name = "R/q/t";
		inner.Children[0].Name = "R/q/t/f";

		host.Source.RaiseChanged(
			new ItemsChangedEventArgs<string>(oldKey: "R/s", newKey: "R/q", mapKey: key => key.StartsWith("R/s", StringComparison.Ordinal) ? "R/q" + key[3..] : key)
		);

		CollectionAssert.AreEqual(new[] { "R", "  R/q", "    R/q/t", "      R/q/t/f", "Z" }, host.Layout());
		CollectionAssert.AreEqual(new[] { "R/q/t/f" }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public async Task AReplacedKeyWithoutAKeyMap_MovesOnlyTheStateOfThatKey()
	{
		FakeNode inner = TreeListTestHost.Folder("R/s/t", TreeListTestHost.File("R/s/t/f"));
		FakeNode middle = TreeListTestHost.Folder("R/s", inner);

		using TreeListTestHost host = new([TreeListTestHost.Folder("R", middle)]);

		await host.Controller.ExpandAsync("R");
		await host.Controller.ExpandAsync("R/s");
		await host.Controller.ExpandAsync("R/s/t");

		middle.Name = "R/q";
		inner.Name = "R/q/t";
		inner.Children[0].Name = "R/q/t/f";

		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>("R/s", "R/q"));

		CollectionAssert.AreEqual(new[] { "R", "  R/q", "    R/q/t" }, host.Layout());
	}

	private static FakeNode BuildFolder(string name, int depth)
	{
		return depth == 0
			? TreeListTestHost.File(name)
			: TreeListTestHost.Folder(name, [.. Enumerable.Range(0, 3).Select(index => BuildFolder($"{name}.{index}", depth - 1))]);
	}

	// Walks the tree the way a naive implementation does and keeps the children of every row that the controller shows as expanded.
	private static List<string> Reference(IReadOnlyList<FakeNode> roots, TreeListController<FakeNode, string> controller)
	{
		HashSet<string> expanded = [.. controller.GetRows(0, controller.RowCount).Where(row => row.IsExpanded).Select(row => row.Descriptor.Label)];
		List<string> labels = [];

		void Walk(FakeNode node)
		{
			labels.Add(node.Name);

			if (!expanded.Contains(node.Name))
				return;

			foreach (FakeNode child in node.Children)
				Walk(child);
		}

		foreach (FakeNode root in roots)
			Walk(root);

		return labels;
	}
}
