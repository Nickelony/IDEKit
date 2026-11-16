using System.Windows;
using System.Windows.Controls;
using static Nickelony.Toolkit.SpacedPanels.Wpf.Tests.SpacedPanelTestHelpers;

namespace Nickelony.Toolkit.SpacedPanels.Wpf.Tests;

/// <summary>
/// Verifies the rectangles and desired sizes of the grid against the numbers of the Avalonia 12.1.3 grid
/// with the same children, which a probe measured. The one documented difference is a child that spans several tracks.
/// </summary>
[STATestClass]
public sealed class SpacedGridTests
{
	private static SpacedGrid Create(double columnSpacing, double rowSpacing, string? columns, string? rows)
	{
		SpacedGrid grid = new() { ColumnSpacing = columnSpacing, RowSpacing = rowSpacing };

		if (columns is not null)
		{
			foreach (GridLength length in GridLengthList.Parse(columns))
				grid.ColumnDefinitions.Add(new ColumnDefinition { Width = length });
		}

		if (rows is not null)
		{
			foreach (GridLength length in GridLengthList.Parse(rows))
				grid.RowDefinitions.Add(new RowDefinition { Height = length });
		}

		return grid;
	}

	[TestMethod]
	public void ThreeAutoColumnsAreSeparatedByTheColumnSpacing()
	{
		SpacedGrid grid = Create(columnSpacing: 10, rowSpacing: 0, columns: "Auto,Auto,Auto", rows: null);

		for (int column = 0; column < 3; column++)
			grid.AddAt(new StubElement(50, 20), column: column);

		grid.Layout(double.PositiveInfinity, double.PositiveInfinity);

		Assert.AreEqual("170x20", Desired(grid));
		Assert.AreEqual("[0,0,50,20] [60,0,50,20] [120,0,50,20]", Slots(grid));
	}

	[TestMethod]
	public void StarColumnsShareTheRoomLeftAfterTheGaps()
	{
		SpacedGrid grid = Create(columnSpacing: 10, rowSpacing: 0, columns: "*,*", rows: null);

		grid.AddAt(new StubElement(0, 20), column: 0);
		grid.AddAt(new StubElement(0, 20), column: 1);

		grid.Layout(210, 20);

		Assert.AreEqual("[0,0,100,20] [110,0,100,20]", Slots(grid));
	}

	[TestMethod]
	public void AChildThatSpansTwoAutoColumnsIsSizedWithoutTheGapItSpans()
	{
		// Avalonia gives a desired width of 200 and columns of 95 and 95. The base grid sizes the tracks here, so the gap that the spanning child
		// covers is added after the tracks are sized: the grid asks for 210 and the columns are 100 and 100.
		SpacedGrid grid = Create(columnSpacing: 10, rowSpacing: 0, columns: "Auto,Auto", rows: "Auto,Auto");

		grid.AddAt(new StubElement(50, 20), row: 0, column: 0);

		StubElement second = grid.AddAt(new StubElement(50, 20), row: 0, column: 1);
		StubElement spanning = grid.AddAt(child: new StubElement(200, 20), row: 1, column: 0, columnSpan: 2);

		grid.Layout(double.PositiveInfinity, double.PositiveInfinity);

		Assert.AreEqual("210x40", Desired(grid));
		Assert.AreEqual("[110,0,100,20]", Slot(second));
		Assert.AreEqual("[0,20,210,20]", Slot(spanning));
	}

	[TestMethod]
	public void AChildThatSpansTwoAutoRowsIsSizedWithoutTheGapItSpans()
	{
		SpacedGrid grid = Create(columnSpacing: 0, rowSpacing: 10, columns: null, rows: "Auto,Auto");

		StubElement spanning = grid.AddAt(new StubElement(20, 100), row: 0, rowSpan: 2);

		grid.Layout(double.PositiveInfinity, double.PositiveInfinity);

		Assert.AreEqual("20x110", Desired(grid));
		Assert.AreEqual("[0,0,20,110]", Slot(spanning));
	}

	[TestMethod]
	public void ASpanningChildIsMeasuredWithTheRoomLeftAfterTheGaps()
	{
		SpacedGrid grid = Create(columnSpacing: 10, rowSpacing: 0, columns: "*,*", rows: null);
		StubWrappingElement spanning = new();

		grid.AddAt(spanning, columnSpan: 2);
		grid.Layout(210, 400);

		// Avalonia measures the child with the full 210; here it wraps at the 200 that the base grid has after the gap.
		Assert.AreEqual(200, spanning.LastConstraint.Width);
	}

	[TestMethod]
	public void ACollapsedRowStillSeparatesTheRowsAroundIt()
	{
		SpacedGrid grid = Create(columnSpacing: 0, rowSpacing: 10, columns: null, rows: "Auto,Auto,Auto");

		grid.AddAt(new StubElement(20, 20), row: 0);
		grid.AddAt(new StubElement(20, 20), row: 1).Visibility = Visibility.Collapsed;
		StubElement last = grid.AddAt(new StubElement(20, 20), row: 2);

		grid.Layout(double.PositiveInfinity, double.PositiveInfinity);

		Assert.AreEqual("20x60", Desired(grid));
		Assert.AreEqual("[0,40,20,20]", Slot(last));
	}

	[TestMethod]
	public void StarRowsHonorTheirMinimumAndMaximumAfterTheGaps()
	{
		SpacedGrid grid = Create(columnSpacing: 0, rowSpacing: 10, columns: null, rows: "Auto,*,Auto,*");

		grid.RowDefinitions[1].MinHeight = 30;
		grid.RowDefinitions[1].MaxHeight = 50;

		for (int row = 0; row < 4; row++)
			grid.AddAt(new StubElement(10, row % 2 == 0 ? 20 : 0), row);

		grid.Layout(100, 200);

		Assert.AreEqual("[0,0,100,20] [0,30,100,50] [0,90,100,20] [0,120,100,80]", Slots(grid));
	}

	[TestMethod]
	public void AStarRowWithALargeMinimumKeepsItsMinimumInATooSmallGrid()
	{
		SpacedGrid grid = Create(columnSpacing: 0, rowSpacing: 10, columns: null, rows: "*,*");

		grid.RowDefinitions[1].MinHeight = 80;

		grid.AddAt(new StubElement(10, 0), row: 0);
		grid.AddAt(new StubElement(10, 0), row: 1);

		grid.Layout(100, 100);

		Assert.AreEqual("[0,0,100,10] [0,20,100,80]", Slots(grid));
	}

	[TestMethod]
	public void FixedColumnsWithoutChildrenAddTheirGaps()
	{
		SpacedGrid grid = Create(columnSpacing: 10, rowSpacing: 10, columns: "20,20,20", rows: null);

		grid.Layout(double.PositiveInfinity, double.PositiveInfinity);

		Assert.AreEqual("80x0", Desired(grid));
	}

	[TestMethod]
	public void AGridWithoutDefinitionsHasOneCellAndNoGap()
	{
		SpacedGrid grid = Create(columnSpacing: 10, rowSpacing: 10, columns: null, rows: null);
		StubElement child = grid.AddAt(new StubElement(30, 30));

		grid.Layout(100, 100);

		Assert.AreEqual("30x30", Desired(grid));
		Assert.AreEqual("[0,0,100,100]", Slot(child));
	}

	[TestMethod]
	public void ASingleTrackAddsNoGap()
	{
		SpacedGrid grid = Create(columnSpacing: 10, rowSpacing: 10, columns: "*", rows: "*");
		StubElement child = grid.AddAt(new StubElement(30, 30));

		grid.Layout(100, 100);

		Assert.AreEqual("30x30", Desired(grid));
		Assert.AreEqual("[0,0,100,100]", Slot(child));
	}

	[TestMethod]
	public void ADefinitionOffsetIgnoresTheGap()
	{
		SpacedGrid grid = Create(columnSpacing: 10, rowSpacing: 0, columns: "Auto,Auto", rows: null);

		grid.AddAt(new StubElement(50, 20), column: 0);
		StubElement second = grid.AddAt(new StubElement(50, 20), column: 1);
		grid.Layout(200, 20);

		Assert.AreEqual(50, grid.ColumnDefinitions[1].Offset);
		Assert.AreEqual("[60,0,50,20]", Slot(second));
	}

	[TestMethod]
	public void ANegativeSpacingOverlapsTheTracks()
	{
		SpacedGrid grid = Create(columnSpacing: -10, rowSpacing: 0, columns: "Auto,Auto", rows: null);

		grid.AddAt(new StubElement(50, 20), column: 0);
		StubElement second = grid.AddAt(new StubElement(50, 20), column: 1);
		grid.Layout(double.PositiveInfinity, 20);

		Assert.AreEqual("90x20", Desired(grid));
		Assert.AreEqual("[40,0,50,20]", Slot(second));
	}

	[TestMethod]
	public void ASpacingThatIsNotFiniteIsRejectedWhenItIsSet()
	{
		SpacedGrid grid = new();

		Assert.Throws<ArgumentException>(() => grid.ColumnSpacing = double.NaN);
		Assert.Throws<ArgumentException>(() => grid.RowSpacing = double.PositiveInfinity);
		Assert.AreEqual(0, grid.ColumnSpacing);
	}

	[TestMethod]
	public void ChangingTheSpacingInvalidatesTheMeasure()
	{
		SpacedGrid grid = Create(columnSpacing: 10, rowSpacing: 0, columns: "Auto,Auto", rows: null);

		grid.AddAt(new StubElement(50, 20), column: 0);
		grid.AddAt(new StubElement(50, 20), column: 1);

		grid.Layout(200, 20);
		grid.ColumnSpacing = 20;

		Assert.IsFalse(grid.IsMeasureValid);

		grid.Layout(200, 20);

		Assert.AreEqual("120x20", Desired(grid));
	}

	[TestMethod]
	public void StarColumnsGetTheSameNumberOfDevicePixelsUnderLayoutRoundingAtOneAndAHalfScale()
	{
		SpacedGrid grid = Create(columnSpacing: 5, rowSpacing: 0, columns: "*,*,*", rows: null);

		grid.UseLayoutRounding = true;
		System.Windows.Media.VisualTreeHelper.SetRootDpi(grid, new DpiScale(1.5, 1.5));

		for (int column = 0; column < 3; column++)
			grid.AddAt(new StubElement(0, 10), column: column);

		grid.Layout(101, 10);

		// A gap of 5 is 7.5 device pixels, which rounds to 8, so every gap covers 8 device pixels.
		double[] edges = [.. grid.Children.Cast<UIElement>().Select(child => child.TranslatePoint(new Point(), grid).X * 1.5)];

		Assert.AreEqual(8, Math.Round(edges[1] - (edges[0] + (((FrameworkElement)grid.Children[0]).RenderSize.Width * 1.5))));
		Assert.AreEqual(8, Math.Round(edges[2] - (edges[1] + (((FrameworkElement)grid.Children[1]).RenderSize.Width * 1.5))));
	}

	[TestMethod]
	public void AGridInARightToLeftFlowIsMirroredAsAGridIs()
	{
		Grid host = new() { Width = 200 };
		SpacedGrid grid = Create(columnSpacing: 10, rowSpacing: 0, columns: "Auto,Auto", rows: null);

		grid.FlowDirection = FlowDirection.RightToLeft;
		grid.HorizontalAlignment = HorizontalAlignment.Left;

		StubElement first = grid.AddAt(new StubElement(50, 20), column: 0);
		StubElement second = grid.AddAt(new StubElement(50, 20), column: 1);

		host.Children.Add(grid);
		host.Layout(200, 20);

		Assert.AreEqual(110, first.TranslatePoint(new Point(), host).X);
		Assert.AreEqual(50, second.TranslatePoint(new Point(), host).X);
	}

	[TestMethod]
	public void ALeafUnderNestedGridsIsArrangedTwiceAtMostAtEveryDepth()
	{
		for (int depth = 1; depth <= 6; depth++)
		{
			StubElement leaf = new(10, 10);
			UIElement inner = leaf;
			SpacedGrid outer = new();

			for (int level = 0; level < depth; level++)
			{
				outer = Create(columnSpacing: 4, rowSpacing: 4, columns: "Auto,Auto", rows: "Auto,Auto");

				outer.AddAt(new StubElement(10, 10), row: 0, column: 0);
				outer.AddAt(inner, row: 1, column: 1);

				inner = outer;
			}

			outer.Layout(500, 500);

			Assert.AreEqual(2, leaf.ArrangeCount, $"depth {depth}");

			Assert.AreEqual(
				depth * 14,
				(int)leaf.TranslatePoint(new Point(), outer).X,
				$"depth {depth}: each level adds a cell of 10 and a gap of 4"
			);
		}
	}

	[TestMethod]
	public void ALeafBehindAnIntermediateElementIsArrangedTwiceAtMostAtEveryDepth()
	{
		for (int depth = 1; depth <= 6; depth++)
		{
			StubElement leaf = new(10, 10);
			UIElement inner = leaf;
			SpacedGrid outer = new();

			for (int level = 0; level < depth; level++)
			{
				outer = Create(columnSpacing: 4, rowSpacing: 4, columns: "Auto,Auto", rows: "Auto,Auto");

				outer.AddAt(new StubElement(10, 10), row: 0, column: 0);
				outer.AddAt(new Border { Child = inner }, row: 1, column: 1);

				inner = outer;
			}

			outer.Layout(500, 500);

			Assert.IsTrue(leaf.ArrangeCount <= 2, $"depth {depth}: the leaf was arranged {leaf.ArrangeCount} times");
			Assert.AreEqual(depth * 14, (int)leaf.TranslatePoint(new Point(), outer).X, $"depth {depth}");
		}
	}

	[TestMethod]
	public void ANestedGridIsArrangedAgainWhenItsParentMovesIt()
	{
		SpacedGrid outer = Create(columnSpacing: 8, rowSpacing: 8, columns: "Auto,Auto", rows: "Auto,Auto");
		SpacedGrid inner = Create(columnSpacing: 4, rowSpacing: 0, columns: "Auto,Auto", rows: null);

		outer.AddAt(inner, row: 0, column: 0);
		StubElement probe = inner.AddAt(new StubElement(10, 10), column: 1);
		outer.AddAt(new StubElement(10, 10), row: 1, column: 1);

		outer.Layout(300, 200);

		Assert.AreEqual(4, probe.TranslatePoint(new Point(), outer).X);

		inner.ColumnSpacing = 30;
		outer.InvalidateMeasure();
		outer.Layout(300, 200);

		Assert.AreEqual(30, probe.TranslatePoint(new Point(), outer).X);
	}
}
