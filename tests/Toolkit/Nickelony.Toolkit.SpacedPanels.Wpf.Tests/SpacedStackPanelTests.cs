using System.Windows;
using System.Windows.Controls;
using static Nickelony.Toolkit.SpacedPanels.Wpf.Tests.SpacedPanelTestHelpers;

namespace Nickelony.Toolkit.SpacedPanels.Wpf.Tests;

/// <summary>
/// Verifies the stack panel against the numbers of the Avalonia 12.1.3 stack panel with the same children,
/// which a probe measured.
/// </summary>
[STATestClass]
public sealed class SpacedStackPanelTests
{
	private static SpacedStackPanel Vertical(double spacing, params StubElement[] children)
	{
		SpacedStackPanel stack = new() { Spacing = spacing };

		foreach (StubElement child in children)
			stack.Children.Add(child);

		return stack;
	}

	private static StubElement[] Three(int collapsed = -1)
	{
		StubElement[] children = [new(20, 20), new(20, 20), new(20, 20)];

		if (collapsed >= 0)
			children[collapsed].Visibility = Visibility.Collapsed;

		return children;
	}

	[TestMethod]
	public void ThreeChildrenAreSeparatedByTheSpacing()
	{
		SpacedStackPanel stack = Vertical(10, Three()).Layout(100, double.PositiveInfinity);

		Assert.AreEqual("20x80", Desired(stack));
		Assert.AreEqual("[0,0,100,20] [0,30,100,20] [0,60,100,20]", Slots(stack));
	}

	[TestMethod]
	[DataRow(0, "collapsed [0,0,100,20] [0,30,100,20]")]
	[DataRow(1, "[0,0,100,20] collapsed [0,30,100,20]")]
	[DataRow(2, "[0,0,100,20] [0,30,100,20] collapsed")]
	public void ACollapsedChildTakesNeitherRoomNorGap(int collapsed, string expectedSlots)
	{
		SpacedStackPanel stack = Vertical(10, Three(collapsed)).Layout(100, double.PositiveInfinity);

		Assert.AreEqual("20x50", Desired(stack));
		Assert.AreEqual(expectedSlots, Slots(stack));
	}

	[TestMethod]
	public void ARightAlignedFooterKeepsItsEdgeWhenTheLastButtonIsCollapsed()
	{
		Grid host = new();

		SpacedStackPanel stack = new()
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8,
			HorizontalAlignment = HorizontalAlignment.Right,
		};

		StubElement ok = new(80, 20);
		StubElement cancel = new(80, 20) { Visibility = Visibility.Collapsed };

		stack.Children.Add(ok);
		stack.Children.Add(cancel);
		host.Children.Add(stack);

		host.Layout(300, 20);

		Assert.AreEqual("80x20", Desired(stack));
		Assert.AreEqual(300, ok.TranslatePoint(new Point(ok.RenderSize.Width, 0), host).X);
	}

	[TestMethod]
	public void AHiddenChildKeepsItsRoomAndItsGap()
	{
		StubElement[] children = Three();

		children[1].Visibility = Visibility.Hidden;

		SpacedStackPanel stack = Vertical(10, children).Layout(100, double.PositiveInfinity);

		Assert.AreEqual("20x80", Desired(stack));
		Assert.AreEqual("[0,0,100,20] [0,30,100,20] [0,60,100,20]", Slots(stack));
	}

	[TestMethod]
	public void AHorizontalStackMeasuresItsChildrenWithAnUnboundedWidth()
	{
		SpacedStackPanel stack = new() { Orientation = Orientation.Horizontal, Spacing = 10 };
		StubWrappingElement wrapping = new();

		stack.Children.Add(new StubElement(50, 20));
		stack.Children.Add(wrapping);

		stack.Layout(300, 400);

		Assert.IsTrue(double.IsPositiveInfinity(wrapping.LastConstraint.Width));
		Assert.AreEqual(400, wrapping.LastConstraint.Height);
		Assert.AreEqual(1000, wrapping.DesiredSize.Width);
	}

	[TestMethod]
	public void AChildTallerThanAHorizontalStackKeepsItsHeight()
	{
		SpacedStackPanel stack = new() { Orientation = Orientation.Horizontal, Spacing = 10 };
		StubElement tall = new(30, 40);

		stack.Children.Add(tall);
		stack.Measure(new Size(100, 100));
		stack.Arrange(new Rect(x: 0, y: 0, width: 100, height: 20));

		Assert.AreEqual("[0,0,30,40]", Slot(tall));
	}

	[TestMethod]
	public void AHorizontalStackInARightToLeftFlowStartsAtTheRightEdge()
	{
		Grid host = new() { Width = 200 };

		SpacedStackPanel stack = new()
		{
			Orientation = Orientation.Horizontal,
			Spacing = 10,
			FlowDirection = FlowDirection.RightToLeft,
		};

		StubElement first = new(50, 20);

		stack.HorizontalAlignment = HorizontalAlignment.Left;

		stack.Children.Add(first);
		stack.Children.Add(new StubElement(50, 20));
		host.Children.Add(stack);

		host.Layout(200, 20);

		Assert.AreEqual(110, first.TranslatePoint(new Point(), host).X);
	}

	[TestMethod]
	public void TheStackIsNoScrollInfoSoAScrollViewerScrollsItByPixels()
	{
		Assert.IsInstanceOfType<System.Windows.Controls.Primitives.IScrollInfo>(new StackPanel());
		Assert.IsNotInstanceOfType<System.Windows.Controls.Primitives.IScrollInfo>(new SpacedStackPanel());
	}

	[TestMethod]
	public void TheOrientationAndSpacingChangeTheMeasureAndComeFromAStyle()
	{
		SpacedStackPanel stack = Vertical(10, Three());

		stack.Layout(100, 100);
		stack.Spacing = 5;

		Assert.IsFalse(stack.IsMeasureValid);

		stack.Layout(100, 100);
		stack.Orientation = Orientation.Horizontal;

		Assert.IsFalse(stack.IsMeasureValid);

		Style style = new(typeof(SpacedStackPanel));

		style.Setters.Add(new Setter(SpacedStackPanel.SpacingProperty, 7.0));

		Assert.AreEqual(7, new SpacedStackPanel { Style = style }.Spacing);
	}

	[TestMethod]
	public void ASpacingThatIsNotFiniteIsRejected() => Assert.Throws<ArgumentException>(() => new SpacedStackPanel().Spacing = double.NaN);
}
