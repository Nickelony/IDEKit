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
	private static readonly FakeViewNode[] s_roots =
	[
		new("A", new FakeViewNode("a1"), new FakeViewNode("a2")),
		new("B", new FakeViewNode("b1")),
		new("C"),
	];

	// Both folders start loading, so the view draws A, a loading row, B, a loading row and C. Then A answers while B is still out, which the
	// controller holds back: the live list is A, a1, a2, B, a loading row and C, and the view still draws the list from before.
	private static ViewTestHost CreateHeldHost(GatedViewSource source)
	{
		var host = new ViewTestHost(s_roots, height: 8 * ViewTestHost.RowHeight, gated: source);

		_ = host.Controller.ExpandAsync("A");
		_ = host.Controller.ExpandAsync("B");

		source.Release(s_roots[0]);

		return host;
	}

	[TestMethod]
	public void AClickInsideTheHold_SelectsTheRowThatIsDrawnThere_NotTheRowOfTheLiveList()
	{
		var source = new GatedViewSource();
		using ViewTestHost host = CreateHeldHost(source);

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
		using ViewTestHost host = CreateHeldHost(source);

		// The third folder shows at the fifth drawn row and at the sixth live row.
		host.Press(4);
		host.Release(4);

		Assert.AreSequenceEqual(["C"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void AfterThePublishLands_AClickActsOnTheRowsOfTheNewList()
	{
		var source = new GatedViewSource();
		using ViewTestHost host = CreateHeldHost(source);

		source.Release(s_roots[1]);

		Assert.AreEqual(6, host.Controller.RowCount);

		host.View.Refresh();

		host.Press(2);
		host.Release(2);

		Assert.AreSequenceEqual(["a2"], [.. host.Controller.SelectedKeys]);
	}
}
