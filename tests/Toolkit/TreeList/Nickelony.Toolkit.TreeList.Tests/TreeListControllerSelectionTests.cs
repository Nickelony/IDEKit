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

			TreeListControllerOptions.Default with
			{
				SelectionMode = mode,
			}
		);
	}

	[TestMethod]
	public void SelectRow_Plain_SelectsOnlyThatRowAndMakesItCurrent()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(2, InputModifiers.None);

		Assert.AreSequenceEqual(["d"], [.. host.Controller.SelectedKeys]);
		Assert.AreEqual(2, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void SelectRow_WithPrimary_TogglesTheRow()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);

		host.Controller.SelectRow(3, InputModifiers.Primary);
		host.Controller.SelectRow(1, InputModifiers.Primary);

		Assert.AreSequenceEqual(["e"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void SelectRow_WithShift_SelectsTheRangeFromTheAnchor()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);

		host.Controller.SelectRow(3, InputModifiers.Shift);

		Assert.AreSequenceEqual(["c", "d", "e"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void SelectRow_WithShift_KeepsTheAnchorForTheNextRange()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(3, InputModifiers.Shift);

		host.Controller.SelectRow(2, InputModifiers.Shift);

		Assert.AreSequenceEqual(["c", "d"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void SelectRow_WithPrimaryAndShift_AddsTheRangeToTheSelection()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(0, InputModifiers.None);
		host.Controller.SelectRow(2, InputModifiers.Primary);

		host.Controller.SelectRow(3, InputModifiers.Primary | InputModifiers.Shift);

		Assert.AreSequenceEqual(["src", "d", "e"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public async Task SelectRow_WithShift_SpansTheVisibleRowsOfAnExpandedGroup()
	{
		using TreeListTestHost host = CreateHost();
		await host.Controller.ExpandAsync("src");
		host.Controller.SelectRow(0, InputModifiers.None);

		host.Controller.SelectRow(3, InputModifiers.Shift);

		Assert.AreSequenceEqual(["src", "a.cs", "b.cs", "c"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void SelectRow_InSingleMode_IgnoresTheModifiers()
	{
		using TreeListTestHost host = CreateHost(TreeListSelectionMode.Single);
		host.Controller.SelectRow(1, InputModifiers.None);

		host.Controller.SelectRow(3, InputModifiers.Primary | InputModifiers.Shift);

		Assert.AreSequenceEqual(["e"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void SelectKeys_InSingleMode_KeepsTheLastKeyOnly()
	{
		using TreeListTestHost host = CreateHost(TreeListSelectionMode.Single);

		host.Controller.SelectKeys(["c", "d"]);
		Assert.AreSequenceEqual(["d"], [.. host.Controller.SelectedKeys]);

		host.Controller.SelectTransferred(["d", "e"]);
		Assert.AreSequenceEqual(["e"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void SelectRow_WithoutSelection_OnlyMovesTheCurrentRow()
	{
		using TreeListTestHost host = CreateHost(TreeListSelectionMode.None);

		host.Controller.SelectRow(2, InputModifiers.None);

		Assert.AreEqual(0, host.Controller.SelectedCount);
		Assert.AreEqual(2, host.Controller.CurrentRowIndex);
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
		host.Controller.SelectRow(1, InputModifiers.Primary);
		host.Controller.SelectRow(3, InputModifiers.Primary);

		string[] roots = [.. host.Controller.GetSelectedRoots().Select(row => row.Key)];

		Assert.AreSequenceEqual(["src", "c"], roots);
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

		Assert.AreSequenceEqual(["d"], [.. host.Controller.SelectedKeys]);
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
		Assert.AreSequenceEqual(["e"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void BeginPress_WithPrimaryOnOneOfSeveralSelectedRows_KeepsTheSelectionUntilTheRelease()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(3, InputModifiers.Shift);

		bool deferred = host.Controller.BeginPress(2, InputModifiers.Primary);

		Assert.IsTrue(deferred);
		Assert.AreEqual(3, host.Controller.SelectedCount);
	}

	[TestMethod]
	public void CompletePress_AfterAPrimaryPress_TogglesThePressedRow()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(3, InputModifiers.Shift);

		_ = host.Controller.BeginPress(2, InputModifiers.Primary);
		host.Controller.CompletePress(2, InputModifiers.None);

		Assert.AreSequenceEqual(["c", "e"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void CancelPress_AfterAPrimaryPress_KeepsTheWholeSelection()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(3, InputModifiers.Shift);

		_ = host.Controller.BeginPress(2, InputModifiers.Primary);

		host.Controller.CancelPress();
		host.Controller.CompletePress(2, InputModifiers.Primary);

		Assert.AreEqual(3, host.Controller.SelectedCount);
	}

	[TestMethod]
	public void BeginPress_WithPrimaryOnTheOnlySelectedRow_TogglesItAtOnce()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(2, InputModifiers.None);

		bool deferred = host.Controller.BeginPress(2, InputModifiers.Primary);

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
	public async Task Collapse_DropsTheSelectionBelowAndMovesTheCurrentRowToTheCollapsedItem()
	{
		using TreeListTestHost host = CreateHost();
		await host.Controller.ExpandAsync("src");
		host.Controller.SelectRow(2, InputModifiers.None);

		host.Controller.Collapse("src");

		Assert.AreEqual(0, host.Controller.SelectedCount);
		Assert.AreEqual(0, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void SelectedItems_SurviveAReloadOfTheirParent()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(2, InputModifiers.None);

		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

		Assert.AreSequenceEqual(["d"], [.. host.Controller.SelectedKeys]);
		Assert.AreEqual(2, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void ACurrentItemThatVanishes_MovesTheCurrentRowToTheRowThatTookItsPlace()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(2, InputModifiers.None);
		host.Roots.RemoveAll(node => node.Name == "d");

		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

		Assert.AreEqual(0, host.Controller.SelectedCount);
		Assert.AreEqual(2, host.Controller.CurrentRowIndex);
		Assert.AreEqual("e", host.Controller.GetRowSnapshot(host.Controller.CurrentRowIndex)?.Item.Name);
	}

	[TestMethod]
	public void ACurrentLastItemThatVanishes_MovesTheCurrentRowToTheNewLastRow()
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(3, InputModifiers.None);
		host.Roots.RemoveAll(node => node.Name == "e");

		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

		Assert.AreEqual(2, host.Controller.CurrentRowIndex);
	}

	[TestMethod]
	public void SelectKeys_SelectsAKeyBeforeItsRowExists()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectKeys(["new"]);
		host.Roots.Add(TreeListTestHost.File("new"));
		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

		Assert.IsTrue(host.Controller.GetRows(4, 1)[0].IsSelected);
	}

	[TestMethod]
	public void ADeferredPress_CompletesOnTheItemItBeganOn_WhenRowsCameInAboveItMeanwhile()
	{
		using TreeListTestHost host = CreateHost();

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(3, InputModifiers.Shift);

		// The press is on a selected row of several, so it waits for the release.
		Assert.IsTrue(host.Controller.BeginPress(2, InputModifiers.None));

		// A row comes in above, so the pressed item has another index when the release arrives.
		host.Roots.Insert(0, TreeListTestHost.File("aa"));
		host.Source.RaiseItemsChanged(new ItemsChangedEventArgs<string>());

		host.Controller.CompletePress(2, InputModifiers.None);

		Assert.AreSequenceEqual(["d"], [.. host.Controller.SelectedKeys]);
	}
}
