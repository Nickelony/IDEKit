using System.Windows;
using System.Windows.Controls;
using static Nickelony.Toolkit.SpacedPanels.Wpf.Tests.SpacedPanelTestHelpers;

namespace Nickelony.Toolkit.SpacedPanels.Wpf.Tests;

/// <summary>
/// Verifies the dock panel against the numbers of the Avalonia 12.1.3 dock panel with the same children,
/// which a probe measured.
/// </summary>
[STATestClass]
public sealed class SpacedDockPanelTests
{
	private static SpacedDockPanel Create(bool lastChildFill, bool collapseTop = false)
	{
		SpacedDockPanel panel = new()
		{
			LastChildFill = lastChildFill,
			HorizontalSpacing = 10,
			VerticalSpacing = 5,
		};

		AddDocked(panel, side: Dock.Left, width: 50, height: 20);

		StubElement top = AddDocked(panel, side: Dock.Top, width: 30, height: 10);

		AddDocked(panel, side: Dock.Right, width: 40, height: 20);
		AddDocked(panel, side: Dock.Bottom, width: 20, height: 8);
		AddDocked(panel, side: Dock.Left, width: 60, height: 30);

		if (collapseTop)
			top.Visibility = Visibility.Collapsed;

		return panel;
	}

	private static StubElement AddDocked(SpacedDockPanel panel, Dock side, double width, double height)
	{
		StubElement child = new(width, height);

		DockPanel.SetDock(child, side);
		panel.Children.Add(child);

		return child;
	}

	[TestMethod]
	public void TheFillingChildGetsTheRoomLeftAfterEveryGap()
	{
		SpacedDockPanel panel = Create(lastChildFill: true).Layout(300, 200);

		Assert.AreEqual("170x58", Desired(panel));
		Assert.AreEqual("[0,0,50,200] [60,0,240,10] [260,15,40,185] [60,192,190,8] [60,15,190,172]", Slots(panel));
	}

	[TestMethod]
	public void AnUnboundedPanelWithAFillingChildIsAsLargeAsItsChildrenAndTheirGaps()
	{
		SpacedDockPanel panel = Create(lastChildFill: true).Layout(double.PositiveInfinity, double.PositiveInfinity);

		Assert.AreEqual("170x58", Desired(panel));
		Assert.AreEqual("[0,0,50,58] [60,0,110,10] [130,15,40,43] [60,50,60,8] [60,15,60,30]", Slots(panel));
	}

	[TestMethod]
	public void WithoutAFillingChildTheGapAfterTheLastDockedChildIsLeftOut()
	{
		SpacedDockPanel panel = Create(lastChildFill: false).Layout(300, 200);

		Assert.AreEqual("170x58", Desired(panel));
		Assert.AreEqual("[0,0,50,200] [60,0,240,10] [260,15,40,185] [60,192,190,8] [60,15,60,172]", Slots(panel));
	}

	[TestMethod]
	public void AnUnboundedPanelWithoutAFillingChildIsAsLargeAsItsChildrenAndTheirGaps()
	{
		SpacedDockPanel panel = Create(lastChildFill: false).Layout(double.PositiveInfinity, double.PositiveInfinity);

		Assert.AreEqual("170x58", Desired(panel));
		Assert.AreEqual("[0,0,50,58] [60,0,110,10] [130,15,40,43] [60,50,60,8] [60,15,60,30]", Slots(panel));
	}

	[TestMethod]
	public void ACollapsedDockedChildTakesNoGap()
	{
		SpacedDockPanel panel = Create(lastChildFill: true, collapseTop: true).Layout(300, 200);

		Assert.AreEqual("170x43", Desired(panel));
		Assert.AreEqual("[0,0,50,200] collapsed [260,0,40,200] [60,192,190,8] [60,0,190,187]", Slots(panel));
	}

	[TestMethod]
	public void ACollapsedDockedChildTakesNoGapInAnUnboundedPanelWithoutAFillingChild()
	{
		SpacedDockPanel panel = Create(lastChildFill: false, collapseTop: true).Layout(double.PositiveInfinity, double.PositiveInfinity);

		Assert.AreEqual("170x43", Desired(panel));
		Assert.AreEqual("[0,0,50,43] collapsed [130,0,40,43] [60,35,60,8] [60,0,60,30]", Slots(panel));
	}

	[TestMethod]
	public void ChildrenDockedPastTheEdgeShrinkToNothing()
	{
		SpacedDockPanel panel = new() { HorizontalSpacing = 10 };

		AddDocked(panel, side: Dock.Left, width: 200, height: 20);
		AddDocked(panel, side: Dock.Left, width: 80, height: 20);
		AddDocked(panel, side: Dock.Left, width: 60, height: 20);

		panel.Layout(250, 40);

		Assert.AreEqual("250x20", Desired(panel));
		Assert.AreEqual("[0,0,200,40] [210,0,40,40] [260,0,0,40]", Slots(panel));
	}

	[TestMethod]
	public void ChangingASpacingInvalidatesTheMeasure()
	{
		SpacedDockPanel panel = Create(lastChildFill: true).Layout(300, 200);

		panel.HorizontalSpacing = 20;

		Assert.IsFalse(panel.IsMeasureValid);

		panel.Layout(300, 200);
		panel.VerticalSpacing = 20;

		Assert.IsFalse(panel.IsMeasureValid);
	}

	[TestMethod]
	public void ASpacingThatIsNotFiniteIsRejected() =>
		Assert.Throws<ArgumentException>(() => new SpacedDockPanel().VerticalSpacing = double.NegativeInfinity);
}
