namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>
/// A node that left the tree keeps its links, so an edit, a load or an expand that still holds it must change no row
/// of the live tree.
/// </summary>
[TestClass]
public sealed class TreeListControllerDetachedNodeTests
{
	private readonly ScriptedEditPolicy _policy = new();

	private static void AssertConsistent(TreeListController<FakeNode, string> controller, params string[] expectedLabels)
	{
		string[] enumerated = [.. controller.GetRows(0, 100).Select(row => row.Descriptor.Label)];

		Assert.AreSequenceEqual(expectedLabels, enumerated);
		Assert.AreEqual(expectedLabels.Length, controller.RowCount);

		for (int index = 0; index < expectedLabels.Length; index++)
			Assert.AreEqual(index, controller.FindRowIndex(expectedLabels[index]));
	}

	[TestMethod]
	public async Task CancelEdit_AfterTheParentOfANewItemWasReplaced_LeavesTheRowsConsistent()
	{
		using TreeListTestHost host = new(
			[TreeListTestHost.File("A"), TreeListTestHost.Folder("F"), TreeListTestHost.File("Z")],
			editPolicy: _policy
		);

		Assert.IsTrue(await host.Controller.BeginCreateAsync("F", isContainer: true));

		host.Roots[1] = TreeListTestHost.Folder("F/x");
		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

		Assert.IsNull(host.Controller.Edit);

		host.Controller.CancelEdit();

		AssertConsistent(host.Controller, "A", "F/x", "Z");
	}

	[TestMethod]
	public async Task Escape_AfterTheParentOfANewItemWasReplaced_IsNotConsumedByAnEditThatEnded()
	{
		using TreeListTestHost host = new(
			[TreeListTestHost.File("A"), TreeListTestHost.Folder("F"), TreeListTestHost.File("Z")],
			editPolicy: _policy
		);

		_ = await host.Controller.BeginCreateAsync("F", isContainer: true);

		host.Roots[1] = TreeListTestHost.Folder("F/x");
		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

		Assert.IsFalse(host.Controller.HandleKey(TreeListKeyKind.Escape, InputModifiers.None, pageSize: 10));
		Assert.IsTrue(host.Controller.HandleTextInput("z"));
	}

	[TestMethod]
	public async Task CommitEditAsync_WhenTheSourceReplacesTheParentDuringTheCommit_LeavesTheRowsConsistent()
	{
		using TreeListTestHost host = new(
			[TreeListTestHost.File("A"), TreeListTestHost.Folder("F"), TreeListTestHost.File("Z")],
			editPolicy: _policy
		);

		_policy.CommitRequest = request =>
		{
			host.Roots[1] = TreeListTestHost.Folder("F/x");
			host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

			return TreeListEditResult.Committed("F/x");
		};

		_ = await host.Controller.BeginCreateAsync("F", isContainer: true);

		TreeListEditOutcome outcome = await host.Controller.CommitEditAsync("x");

		Assert.AreEqual(TreeListEditOutcome.Committed, outcome);
		Assert.IsNull(host.Controller.Edit);

		AssertConsistent(host.Controller, "A", "F/x", "Z");
	}

	[TestMethod]
	public void BeginRename_OfARowThatTheSourceRemoved_EndsTheEdit()
	{
		using TreeListTestHost host = new([TreeListTestHost.File("a"), TreeListTestHost.File("b")], editPolicy: _policy);
		host.Controller.SelectRow(0, InputModifiers.None);

		Assert.IsTrue(host.Controller.BeginRename());

		host.Roots.RemoveAt(0);
		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

		Assert.IsNull(host.Controller.Edit);
		Assert.IsTrue(host.Controller.HandleTextInput("b"));
	}

	[TestMethod]
	public async Task Collapse_OfTheParentOfANewItem_EndsTheEditAndRemovesThePlaceholder()
	{
		using TreeListTestHost host = new(
			[TreeListTestHost.Folder("F", TreeListTestHost.File("child")), TreeListTestHost.File("Z")],
			editPolicy: _policy
		);

		_ = await host.Controller.BeginCreateAsync("F", isContainer: false);

		host.Controller.Collapse("F");

		Assert.IsNull(host.Controller.Edit);

		await host.Controller.ExpandAsync("F");

		AssertConsistent(host.Controller, "F", "child", "Z");
	}

	[TestMethod]
	public async Task ExpandSubtreeAsync_WhenTheItemLeavesTheTreeMidway_ChangesNoRowOfTheLiveTree()
	{
		FakeNode lib = TreeListTestHost.Folder("lib", TreeListTestHost.Folder("one"), TreeListTestHost.Folder("two"));
		FakeNode one = lib.Children[0];

		GatedTreeListSource source = new([lib, TreeListTestHost.File("readme")]);

		using TreeListController<FakeNode, string> controller = new(
			source,
			new TreeListControllerHooks<FakeNode> { DescribeItem = node => new TreeListItemDescriptor(node.Name) }
		);

		Task expanding = controller.ExpandSubtreeAsync("lib");

		source.Release(lib);
		await TestPolling.UntilAsync(() => source.LoadCount == 2, TestPolling.DefaultTimeout);

		source.Roots[0] = TreeListTestHost.File("other");
		source.RaiseChanged(new ItemsChangedEventArgs<string>());
		source.Release(one);

		await expanding.WaitAsync(TestPolling.DefaultTimeout);

		Assert.AreEqual(2, source.LoadCount);
		AssertConsistent(controller, "other", "readme");
	}

	[TestMethod]
	public async Task BeginCreateAsync_WhenTheParentLeavesTheTreeWhileItsChildrenLoad_DoesNotOpenTheBox()
	{
		FakeNode lib = TreeListTestHost.Folder("lib", TreeListTestHost.File("a.cs"));
		GatedTreeListSource source = new([lib, TreeListTestHost.File("readme")]);

		using TreeListController<FakeNode, string> controller = new(
			source,
			new TreeListControllerHooks<FakeNode> { DescribeItem = node => new TreeListItemDescriptor(node.Name) },
			_policy
		);

		Task<bool> creating = controller.BeginCreateAsync("lib", isContainer: false);
		bool armed = true;

		controller.StateChanged += (_, _) =>
		{
			if (!armed)
				return;

			armed = false;
			source.Roots[0] = TreeListTestHost.File("other");
			source.RaiseChanged(new ItemsChangedEventArgs<string>());
		};

		source.Release(lib);

		Assert.IsFalse(await creating.WaitAsync(TestPolling.DefaultTimeout));
		Assert.IsNull(controller.Edit);

		AssertConsistent(controller, "other", "readme");
	}
}
