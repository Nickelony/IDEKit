using System.Windows;
using System.Windows.Controls;
using static Nickelony.Toolkit.SpacedPanels.Wpf.Tests.SpacedPanelTestHelpers;

namespace Nickelony.Toolkit.SpacedPanels.Wpf.Tests;

/// <summary>Verifies the wrap panel against the numbers of the Avalonia 12.1.3 wrap panel with the same children, which a probe measured.</summary>
[STATestClass]
public sealed class SpacedWrapPanelTests
{
	private static SpacedWrapPanel Create(Orientation orientation, int count, double itemWidth = double.NaN, double itemHeight = double.NaN, int collapsed = -1)
	{
		SpacedWrapPanel panel = new()
		{
			Orientation = orientation,
			ItemSpacing = 5,
			LineSpacing = 8,
			ItemWidth = itemWidth,
			ItemHeight = itemHeight,
		};

		bool horizontal = orientation == Orientation.Horizontal;

		for (int i = 0; i < count; i++)
		{
			panel.Children.Add(
				new StubElement(horizontal ? 40 + i % 2 * 10 : 20 + i % 3 * 5, horizontal ? 20 + i % 3 * 4 : 40 + i % 2 * 10)
				{
					Visibility = i == collapsed ? Visibility.Collapsed : Visibility.Visible,
				}
			);
		}

		return panel;
	}

	[TestMethod]
	public void ItemsWrapIntoLinesSeparatedByTheLineSpacing()
	{
		SpacedWrapPanel panel = Create(Orientation.Horizontal, 7).Layout(130, double.PositiveInfinity);

		Assert.AreEqual("95x124", Desired(panel));

		Assert.AreEqual(
			"[0,0,40,24] [45,0,50,24] [0,32,40,28] [45,32,50,28] [0,68,40,28] [45,68,50,28] [0,104,40,20]",
			Slots(panel)
		);
	}

	[TestMethod]
	public void AnUnboundedPanelKeepsOneLine()
	{
		SpacedWrapPanel panel = Create(Orientation.Horizontal, 7).Layout(double.PositiveInfinity, double.PositiveInfinity);

		Assert.AreEqual("340x28", Desired(panel));

		Assert.AreEqual(
			"[0,0,40,28] [45,0,50,28] [100,0,40,28] [145,0,50,28] [200,0,40,28] [245,0,50,28] [300,0,40,28]",
			Slots(panel)
		);
	}

	[TestMethod]
	public void AVerticalPanelWrapsIntoColumns()
	{
		SpacedWrapPanel panel = Create(Orientation.Vertical, 7).Layout(double.PositiveInfinity, 130);

		Assert.AreEqual("129x95", Desired(panel));

		Assert.AreEqual(
			"[0,0,25,40] [0,45,25,50] [33,0,30,40] [33,45,30,50] [71,0,30,40] [71,45,30,50] [109,0,20,40]",
			Slots(panel)
		);
	}

	[TestMethod]
	public void AFixedItemSizeSizesEveryItem()
	{
		SpacedWrapPanel panel = Create(orientation: Orientation.Horizontal, count: 7, itemWidth: 50, itemHeight: 24).Layout(120, double.PositiveInfinity);

		Assert.AreEqual("105x120", Desired(panel));

		Assert.AreEqual(
			"[0,0,50,24] [55,0,50,24] [0,32,50,24] [55,32,50,24] [0,64,50,24] [55,64,50,24] [0,96,50,24]",
			Slots(panel)
		);
	}

	[TestMethod]
	public void ACollapsedItemTakesNoGap()
	{
		SpacedWrapPanel panel = Create(Orientation.Horizontal, 7, collapsed: 2).Layout(130, double.PositiveInfinity);

		Assert.AreEqual("95x92", Desired(panel));

		Assert.AreEqual(
			"[0,0,40,24] [45,0,50,24] collapsed [0,32,50,24] [55,32,40,24] [0,64,50,28] [55,64,40,28]",
			Slots(panel)
		);
	}

	[TestMethod]
	public void ItemsThatFillALineExactlyStayOnIt()
	{
		SpacedWrapPanel panel = Create(Orientation.Horizontal, 3).Layout(140, double.PositiveInfinity);

		Assert.AreEqual("140x28", Desired(panel));
		Assert.AreEqual("[0,0,40,28] [45,0,50,28] [100,0,40,28]", Slots(panel));
	}

	[TestMethod]
	public void AnItemThatIsOnePixelTooWideStartsTheNextLine()
	{
		SpacedWrapPanel panel = Create(Orientation.Horizontal, 3).Layout(139, double.PositiveInfinity);

		Assert.AreEqual("95x60", Desired(panel));
		Assert.AreEqual("[0,0,40,24] [45,0,50,24] [0,32,40,28]", Slots(panel));
	}

	[TestMethod]
	public void ChangingASpacingInvalidatesTheMeasure()
	{
		SpacedWrapPanel panel = Create(Orientation.Horizontal, 3).Layout(139, double.PositiveInfinity);

		panel.LineSpacing = 2;

		Assert.IsFalse(panel.IsMeasureValid);
	}

	[TestMethod]
	public void ASpacingThatIsNotFiniteIsRejected() =>
		Assert.Throws<ArgumentException>(() => new SpacedWrapPanel().ItemSpacing = double.PositiveInfinity);
}
