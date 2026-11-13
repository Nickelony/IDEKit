namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListControllerSelectionTests
{
	private static TreeListTestHost CreateHost(TreeListSelectionMode mode = TreeListSelectionMode.Extended)
	{
		return new(
			[
				TreeListTestHost.Folder("src", TreeListTestHost.File("a.cs"), TreeListTestHost.File("b.cs")),
				TreeListTestHost.File("c"),
				TreeListTestHost.File("d"),
				TreeListTestHost.File("e"),
			],

			TreeListControllerOptions.Default with { SelectionMode = mode }
		);
	}

	[TestMethod]
	public void SelectRow_Plain_SelectsOnlyThatRowAndFocusesIt()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(2, InputModifiers.None);

		CollectionAssert.AreEqual(new[] { "d" }, host.Controller.SelectedKeys.ToArray());
		Assert.AreEqual(2, host.Controller.FocusIndex);
	}

	[TestMethod]
	public void SelectRow_WithControl_TogglesTheRow()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);

		host.Controller.SelectRow(3, InputModifiers.Control);
		host.Controller.SelectRow(1, InputModifiers.Control);

		CollectionAssert.AreEqual(new[] { "e" }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public void SelectRow_WithShift_SelectsTheRangeFromTheAnchor()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);

		host.Controller.SelectRow(3, InputModifiers.Shift);

		CollectionAssert.AreEqual(new[] { "c", "d", "e" }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public void SelectRow_WithShift_KeepsTheAnchorForTheNextRange()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(3, InputModifiers.Shift);

		host.Controller.SelectRow(2, InputModifiers.Shift);

		CollectionAssert.AreEqual(new[] { "c", "d" }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public void SelectRow_WithControlAndShift_AddsTheRangeToTheSelection()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(0, InputModifiers.None);
		host.Controller.SelectRow(2, InputModifiers.Control);

		host.Controller.SelectRow(3, InputModifiers.Control | InputModifiers.Shift);

		CollectionAssert.AreEqual(new[] { "src", "d", "e" }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public async Task SelectRow_WithShift_SpansTheVisibleRowsOfAnExpandedGroup()
	{
		using TreeListTestHost host = CreateHost();
		await host.Controller.ExpandAsync("src");
		host.Controller.SelectRow(0, InputModifiers.None);

		host.Controller.SelectRow(3, InputModifiers.Shift);

		CollectionAssert.AreEqual(new[] { "src", "a.cs", "b.cs", "c" }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public void SelectRow_InSingleMode_IgnoresTheModifiers()
	{
		using TreeListTestHost host = CreateHost(TreeListSelectionMode.SingleItem);
		host.Controller.SelectRow(1, InputModifiers.None);

		host.Controller.SelectRow(3, InputModifiers.Control | InputModifiers.Shift);

		CollectionAssert.AreEqual(new[] { "e" }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public void SelectKeys_InSingleMode_KeepsTheLastKeyOnly()
	{
		using TreeListTestHost host = CreateHost(TreeListSelectionMode.SingleItem);

		host.Controller.SelectKeys(["c", "d"]);
		CollectionAssert.AreEqual(new[] { "d" }, host.Controller.SelectedKeys.ToArray());

		host.Controller.SelectTransferred(["d", "e"]);
		CollectionAssert.AreEqual(new[] { "e" }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public void SelectRow_WithoutSelection_OnlyMovesTheFocus()
	{
		using TreeListTestHost host = CreateHost(TreeListSelectionMode.None);

		host.Controller.SelectRow(2, InputModifiers.None);

		Assert.AreEqual(0, host.Controller.SelectedCount);
		Assert.AreEqual(2, host.Controller.FocusIndex);
	}

	[TestMethod]
	public void ClearSelection_EmptiesTheSelection()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);

		host.Controller.ClearSelection();

		Assert.AreEqual(0, host.Controller.SelectedCount);
	}

	[TestMethod]
	public async Task GetSelectedRoots_LeavesOutAnItemWhoseAncestorIsSelected()
	{
		using TreeListTestHost host = CreateHost();
		await host.Controller.ExpandAsync("src");

		host.Controller.SelectRow(0, InputModifiers.None);
		host.Controller.SelectRow(1, InputModifiers.Control);
		host.Controller.SelectRow(3, InputModifiers.Control);

		string[] roots = [.. host.Controller.GetSelectedRoots().Select(row => row.Key)];

		CollectionAssert.AreEqual(new[] { "src", "c" }, roots);
	}

	[TestMethod]
	public void BeginPress_OnOneOfSeveralSelectedRows_KeepsTheSelectionUntilTheRelease()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(3, InputModifiers.Shift);

		bool deferred = host.Controller.BeginPress(2, InputModifiers.None);

		Assert.IsTrue(deferred);
		Assert.AreEqual(3, host.Controller.SelectedCount);

		host.Controller.CompletePress(2, InputModifiers.None);

		CollectionAssert.AreEqual(new[] { "d" }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public void CancelPress_AfterADragStart_KeepsTheWholeSelection()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(3, InputModifiers.Shift);

		_ = host.Controller.BeginPress(2, InputModifiers.None);

		host.Controller.CancelPress();
		host.Controller.CompletePress(2, InputModifiers.None);

		Assert.AreEqual(3, host.Controller.SelectedCount);
	}

	[TestMethod]
	public void BeginPress_OnAnUnselectedRow_SelectsItAtOnce()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);

		bool deferred = host.Controller.BeginPress(3, InputModifiers.None);

		Assert.IsFalse(deferred);
		CollectionAssert.AreEqual(new[] { "e" }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public void BeginPress_WithControlOnOneOfSeveralSelectedRows_KeepsTheSelectionUntilTheRelease()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(3, InputModifiers.Shift);

		bool deferred = host.Controller.BeginPress(2, InputModifiers.Control);

		Assert.IsTrue(deferred);
		Assert.AreEqual(3, host.Controller.SelectedCount);
	}

	[TestMethod]
	public void CompletePress_AfterAControlPress_TogglesThePressedRow()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(3, InputModifiers.Shift);

		_ = host.Controller.BeginPress(2, InputModifiers.Control);
		host.Controller.CompletePress(2, InputModifiers.None);

		CollectionAssert.AreEqual(new[] { "c", "e" }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public void CancelPress_AfterAControlPress_KeepsTheWholeSelection()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(3, InputModifiers.Shift);

		_ = host.Controller.BeginPress(2, InputModifiers.Control);

		host.Controller.CancelPress();
		host.Controller.CompletePress(2, InputModifiers.Control);

		Assert.AreEqual(3, host.Controller.SelectedCount);
	}

	[TestMethod]
	public void BeginPress_WithControlOnTheOnlySelectedRow_TogglesItAtOnce()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(2, InputModifiers.None);

		bool deferred = host.Controller.BeginPress(2, InputModifiers.Control);

		Assert.IsFalse(deferred);
		Assert.AreEqual(0, host.Controller.SelectedCount);
	}

	[TestMethod]
	public void BeginPress_WithShiftOnASelectedRow_ExtendsTheRangeAtOnce()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(2, InputModifiers.Shift);

		bool deferred = host.Controller.BeginPress(3, InputModifiers.Shift);

		Assert.IsFalse(deferred);
		Assert.AreEqual(3, host.Controller.SelectedCount);
	}

	[TestMethod]
	public async Task Collapse_DropsTheSelectionBelowAndMovesTheFocusToTheCollapsedItem()
	{
		using TreeListTestHost host = CreateHost();
		await host.Controller.ExpandAsync("src");
		host.Controller.SelectRow(2, InputModifiers.None);

		host.Controller.Collapse("src");

		Assert.AreEqual(0, host.Controller.SelectedCount);
		Assert.AreEqual(0, host.Controller.FocusIndex);
	}

	[TestMethod]
	public void SelectedItems_SurviveAReloadOfTheirParent()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(2, InputModifiers.None);

		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		CollectionAssert.AreEqual(new[] { "d" }, host.Controller.SelectedKeys.ToArray());
		Assert.AreEqual(2, host.Controller.FocusIndex);
	}

	[TestMethod]
	public void AFocusedItemThatVanishes_MovesTheFocusToTheRowThatTookItsPlace()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(2, InputModifiers.None);
		host.Roots.RemoveAll(node => node.Name == "d");

		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		Assert.AreEqual(0, host.Controller.SelectedCount);
		Assert.AreEqual(2, host.Controller.FocusIndex);
		Assert.AreEqual("e", host.Controller.GetRowSnapshot(host.Controller.FocusIndex)?.Item.Name);
	}

	[TestMethod]
	public void AFocusedLastItemThatVanishes_MovesTheFocusToTheNewLastRow()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(3, InputModifiers.None);
		host.Roots.RemoveAll(node => node.Name == "e");

		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		Assert.AreEqual(2, host.Controller.FocusIndex);
	}

	[TestMethod]
	public void SelectKeys_SelectsAKeyBeforeItsRowExists()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectKeys(["new"]);
		host.Roots.Add(TreeListTestHost.File("new"));
		host.Source.RaiseChanged(new ItemsChangedEventArgs<string>());

		Assert.IsTrue(host.Controller.GetRows(4, 1)[0].IsSelected);
	}
}
