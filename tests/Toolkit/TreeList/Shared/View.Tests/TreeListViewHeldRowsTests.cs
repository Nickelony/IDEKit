#if AVALONIA
namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Pins what a click does while the controller holds back the publish of rows that the answers of folders changed: it acts on the row the view
/// drew under the pointer, and not on the row that the live list has at that index.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class TreeListViewHeldRowsTests
{
	[TestMethod]
	public void AClickInsideTheHold_SelectsTheRowThatIsDrawnThere_NotTheRowOfTheLiveList()
	{
		var source = new GatedViewSource();
		using ViewTestHost host = GatedViewSource.CreateHeldHost(source);

		Assert.AreEqual(6, host.Controller.RowCount, "The answer of the first folder changed the live rows.");
		Assert.AreEqual("B", host.Controller.GetRows(3, 1)[0].Key);

		// The view still draws B at its third row, where the live list holds a2.
		host.Press(2);
		host.Release(2);

		Assert.AreSequenceEqual(["B"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void AClickInsideTheHold_OnARowThatTheLiveListLostFromThatPlace_StillFindsTheRowByItsKey()
	{
		var source = new GatedViewSource();
		using ViewTestHost host = GatedViewSource.CreateHeldHost(source);

		// The third folder shows at the fifth drawn row and at the sixth live row.
		host.Press(4);
		host.Release(4);

		Assert.AreSequenceEqual(["C"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void AfterThePublishLands_AClickActsOnTheRowsOfTheNewList()
	{
		var source = new GatedViewSource();
		using ViewTestHost host = GatedViewSource.CreateHeldHost(source);

		source.Release(GatedViewSource.HeldRoots[1]);

		Assert.AreEqual(6, host.Controller.RowCount);

		host.View.Refresh();

		host.Press(2);
		host.Release(2);

		Assert.AreSequenceEqual(["a2"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void AClickOnTheEmptySpaceBelowTheDrawnRows_SelectsNothing_WhateverTheLiveListHoldsThere()
	{
		var source = new GatedViewSource();
		using ViewTestHost host = GatedViewSource.CreateHeldHost(source);

		// The view drew five rows, so its sixth is empty, and the live list has a sixth row.
		Assert.AreEqual("C", host.Controller.GetRows(5, 1)[0].Key);

		host.Press(5);
		host.Release(5);

		Assert.IsEmpty(host.Controller.SelectedKeys);
	}

	[TestMethod]
	public void APressOnALoadingRowThatMovedWithItsFolder_LeavesTheSelectionAlone()
	{
		var source = new GatedViewSource();
		using ViewTestHost host = GatedViewSource.CreateHeldHost(source, selected: "C");

		// The drawn loading row of B is the first row below B, which the live list has one row further down.
		host.Press(3);
		host.Release(3);

		Assert.AreSequenceEqual(["C"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void APressOnALoadingRowThatLeftTheList_LeavesTheSelectionAlone()
	{
		var source = new GatedViewSource();
		using ViewTestHost host = GatedViewSource.CreateHeldHost(source, selected: "C");

		// The drawn loading row of A answered, so no loading row stands below A any more.
		host.Press(1);
		host.Release(1);

		Assert.AreSequenceEqual(["C"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void ADropHitOnALoadingRowThatMovedWithItsFolder_FollowsTheFolderToItsLiveIndex()
	{
		var source = new GatedViewSource();
		using ViewTestHost host = GatedViewSource.CreateHeldHost(source);

		// The view draws the loading row of B at its fourth row, and the live list holds it one row further down.
		DropHit hit = host.View.HitAt(x: 100.0, y: ViewTestHost.RowY(3));

		Assert.AreEqual(4, hit.ItemIndex);
	}

	[TestMethod]
	public void ADropHitOnALoadingRowThatLeftTheList_IsNoRow()
	{
		var source = new GatedViewSource();
		using ViewTestHost host = GatedViewSource.CreateHeldHost(source);

		// The loading row of A is drawn at the second row, and A answered, so no loading row stands below it any more.
		Assert.AreEqual(DropHit.None, host.View.HitAt(x: 100.0, y: ViewTestHost.RowY(1)));
	}

	[TestMethod]
	public void ADropHitOnALoadingRowOutsideAHold_IsTheRowItself()
	{
		var source = new GatedViewSource();
		using var host = new ViewTestHost(GatedViewSource.HeldRoots, height: 8 * ViewTestHost.RowHeight, gated: source);

		_ = host.Controller.ExpandAsync("B");

		// The rows are A, B, the loading row of B and C, and the view draws what the list holds.
		Assert.AreEqual(2, host.View.HitAt(x: 100.0, y: ViewTestHost.RowY(2)).ItemIndex);
	}
}
