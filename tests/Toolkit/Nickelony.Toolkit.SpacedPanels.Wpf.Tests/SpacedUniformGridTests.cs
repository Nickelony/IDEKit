using System.Windows;
using static Nickelony.Toolkit.SpacedPanels.Wpf.Tests.SpacedPanelTestHelpers;

namespace Nickelony.Toolkit.SpacedPanels.Wpf.Tests;

/// <summary>
/// Verifies the uniform grid against the numbers of the Avalonia 12.1.3 uniform grid with the same children,
/// which a probe measured at the scale of 100 percent with layout rounding on, as the Avalonia grid runs.
/// </summary>
[STATestClass]
public sealed class SpacedUniformGridTests
{
	private static SpacedUniformGrid Create(int rows, int columns, int firstColumn, int count, int collapsed = -1)
	{
		SpacedUniformGrid grid = new()
		{
			Rows = rows,
			Columns = columns,
			FirstColumn = firstColumn,
			RowSpacing = 6,
			ColumnSpacing = 4,
		};

		for (int i = 0; i < count; i++)
		{
			grid.Children.Add(
				new StubElement(30 + (i % 2 * 6), 20 + (i % 3 * 2)) { Visibility = i == collapsed ? Visibility.Collapsed : Visibility.Visible }
			);
		}

		return grid.AtWholePixels();
	}

	[TestMethod]
	public void AGridWithoutRowsAndColumnsIsAsWideAsItIsHighAndSizesCellsByTheLargestChild()
	{
		SpacedUniformGrid grid = Create(rows: 0, columns: 0, firstColumn: 0, count: 5).Layout(double.PositiveInfinity, double.PositiveInfinity);

		Assert.AreEqual("116x84", Desired(grid));
		Assert.AreEqual("[0,0,36,24] [40,0,36,24] [80,0,36,24] [0,30,36,24] [40,30,36,24]", Slots(grid));
	}

	[TestMethod]
	public void CellsShareTheRoomLeftAfterTheGaps()
	{
		SpacedUniformGrid grid = Create(rows: 0, columns: 0, firstColumn: 0, count: 5).Layout(300, 200);

		Assert.AreEqual("116x84", Desired(grid));
		Assert.AreEqual("[0,0,97,63] [101,0,97,63] [202,0,97,63] [0,69,97,63] [101,69,97,63]", Slots(grid));
	}

	[TestMethod]
	public void TheFirstColumnLeavesTheFirstCellsOfTheFirstRowEmpty()
	{
		SpacedUniformGrid grid = Create(rows: 0, columns: 3, firstColumn: 1, count: 7).Layout(300, 200);

		Assert.AreEqual("116x84", Desired(grid));
		Assert.AreEqual("[101,0,97,63] [202,0,97,63] [0,69,97,63] [101,69,97,63] [202,69,97,63] [0,138,97,63] [101,138,97,63]", Slots(grid));
	}

	[TestMethod]
	public void TheFirstColumnShiftsAnUnboundedGrid()
	{
		SpacedUniformGrid grid = Create(rows: 0, columns: 3, firstColumn: 1, count: 7).Layout(double.PositiveInfinity, double.PositiveInfinity);

		Assert.AreEqual("116x84", Desired(grid));
		Assert.AreEqual("[40,0,36,24] [80,0,36,24] [0,30,36,24] [40,30,36,24] [80,30,36,24] [0,60,36,24] [40,60,36,24]", Slots(grid));
	}

	[TestMethod]
	public void AGridWithOnlyRowsDerivesItsColumns()
	{
		SpacedUniformGrid grid = Create(rows: 2, columns: 0, firstColumn: 0, count: 5).Layout(200, 100);

		Assert.AreEqual("116x54", Desired(grid));
		Assert.AreEqual("[0,0,64,47] [68,0,64,47] [136,0,64,47] [0,53,64,47] [68,53,64,47]", Slots(grid));
	}

	[TestMethod]
	public void ACollapsedChildTakesNoCell()
	{
		SpacedUniformGrid grid = Create(rows: 0, columns: 2, firstColumn: 0, count: 4, collapsed: 1)
			.Layout(double.PositiveInfinity, double.PositiveInfinity);

		Assert.AreEqual("76x54", Desired(grid));
		Assert.AreEqual("[0,0,36,24] collapsed [40,0,36,24] [0,30,36,24]", Slots(grid));
	}

	[TestMethod]
	public void ACollapsedChildTakesNoCellInABoundedGrid()
	{
		SpacedUniformGrid grid = Create(rows: 0, columns: 2, firstColumn: 0, count: 4, collapsed: 1).Layout(200, 100);

		Assert.AreEqual("76x54", Desired(grid));
		Assert.AreEqual("[0,0,98,47] collapsed [102,0,98,47] [0,53,98,47]", Slots(grid));
	}

	[TestMethod]
	public void AFirstColumnPastTheLastColumnCountsAsZero()
	{
		SpacedUniformGrid grid = Create(rows: 0, columns: 3, firstColumn: 5, count: 4).Layout(300, 200);

		Assert.AreEqual("116x54", Desired(grid));
		Assert.AreEqual("[0,0,97,97] [101,0,97,97] [202,0,97,97] [0,103,97,97]", Slots(grid));
	}

	[TestMethod]
	public void AnEmptyGridIsEmpty()
	{
		SpacedUniformGrid grid = Create(rows: 0, columns: 0, firstColumn: 0, count: 0).Layout(100, 100);
		Assert.AreEqual("0x0", Desired(grid));
	}

	[TestMethod]
	public void ChildrenBeyondTheFixedRowsAndColumnsOverflowBelow()
	{
		SpacedUniformGrid grid = Create(rows: 2, columns: 2, firstColumn: 0, count: 5).Layout(200, 100);

		Assert.AreEqual("76x54", Desired(grid));
		Assert.AreEqual("[0,0,98,47] [102,0,98,47] [0,53,98,47] [102,53,98,47] [0,106,98,47]", Slots(grid));
	}

	[TestMethod]
	public void AGridWithOnlyCollapsedChildrenDoesNotDivideByZero()
	{
		SpacedUniformGrid grid = new();

		grid.Children.Add(new StubElement(10, 10) { Visibility = Visibility.Collapsed });
		grid.Layout(100, 100);

		Assert.AreEqual("0x0", Desired(grid));
	}

	[TestMethod]
	public void ChangingASpacingInvalidatesTheMeasure()
	{
		SpacedUniformGrid grid = Create(rows: 0, columns: 0, firstColumn: 0, count: 5).Layout(300, 200);

		grid.ColumnSpacing = 8;

		Assert.IsFalse(grid.IsMeasureValid);
	}

	[TestMethod]
	public void ASpacingThatIsNotFiniteIsRejected() => Assert.Throws<ArgumentException>(() => new SpacedUniformGrid().RowSpacing = double.NaN);
}
