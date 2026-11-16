using System.Windows;
using System.Windows.Controls.Primitives;

namespace Nickelony.Toolkit.SpacedPanels.Wpf;

/// <summary>
/// A <see cref="UniformGrid"/> with a gap between its rows and between its columns, measured and arranged
/// as the Avalonia 12 uniform grid does.
/// </summary>
/// <remarks>
/// Every cell is as large as the largest child asks for, and a collapsed
/// child takes no cell. When <see cref="UniformGrid.Rows"/> and <see cref="UniformGrid.Columns"/>
/// are both 0, the grid is as many rows as columns, enough to hold the visible children.
/// A <see cref="UniformGrid.FirstColumn"/> that is not smaller than the column count counts as 0.
/// </remarks>
public sealed class SpacedUniformGrid : UniformGrid
{
	/// <summary>Identifies the <see cref="RowSpacing"/> dependency property.</summary>
	public static readonly DependencyProperty RowSpacingProperty = PanelSpacing.Register(nameof(RowSpacing), typeof(SpacedUniformGrid));

	/// <summary>Identifies the <see cref="ColumnSpacing"/> dependency property.</summary>
	public static readonly DependencyProperty ColumnSpacingProperty = PanelSpacing.Register(nameof(ColumnSpacing), typeof(SpacedUniformGrid));

	private int _rows;
	private int _columns;
	private int _firstColumn;

	/// <summary>
	/// The gap between two rows, in device-independent pixels, and a negative value overlaps the rows;
	/// defaults to <c>0</c>.
	/// </summary>
	public double RowSpacing
	{
		get => (double)GetValue(RowSpacingProperty);
		set => SetValue(RowSpacingProperty, value);
	}

	/// <summary>
	/// The gap between two columns, in device-independent pixels, and a negative value overlaps the columns;
	/// defaults to <c>0</c>.
	/// </summary>
	public double ColumnSpacing
	{
		get => (double)GetValue(ColumnSpacingProperty);
		set => SetValue(ColumnSpacingProperty, value);
	}

	/// <inheritdoc/>
	protected override Size MeasureOverride(Size constraint)
	{
		UpdateRowsAndColumns();

		double rowGap = PanelSpacing.Resolve(this, RowSpacing, horizontal: false);
		double columnGap = PanelSpacing.Resolve(this, ColumnSpacing, horizontal: true);

		Size cellConstraint = new(
			Share(constraint.Width - ((_columns - 1) * columnGap), _columns),
			Share(constraint.Height - ((_rows - 1) * rowGap), _rows)
		);

		double cellWidth = 0;
		double cellHeight = 0;

		foreach (UIElement child in InternalChildren)
		{
			child.Measure(cellConstraint);

			cellWidth = Math.Max(cellWidth, child.DesiredSize.Width);
			cellHeight = Math.Max(cellHeight, child.DesiredSize.Height);
		}

		cellWidth = PanelSpacing.ResolveSize(this, cellWidth, horizontal: true);
		cellHeight = PanelSpacing.ResolveSize(this, cellHeight, horizontal: false);

		return new Size(
			Math.Max((cellWidth * _columns) + (columnGap * (_columns - 1)), 0),
			Math.Max((cellHeight * _rows) + (rowGap * (_rows - 1)), 0)
		);
	}

	/// <inheritdoc/>
	protected override Size ArrangeOverride(Size arrangeSize)
	{
		double rowGap = PanelSpacing.Resolve(this, RowSpacing, horizontal: false);
		double columnGap = PanelSpacing.Resolve(this, ColumnSpacing, horizontal: true);

		double cellWidth = PanelSpacing.ResolveSize(
			this,
			Math.Max(Share(arrangeSize.Width - ((_columns - 1) * columnGap), _columns), 0),
			horizontal: true
		);

		double cellHeight = PanelSpacing.ResolveSize(this, Math.Max(Share(arrangeSize.Height - ((_rows - 1) * rowGap), _rows), 0), horizontal: false);

		int column = _firstColumn;
		int row = 0;

		foreach (UIElement child in InternalChildren)
		{
			if (!PanelSpacing.TakesPlace(child))
				continue;

			child.Arrange(new Rect(x: column * (cellWidth + columnGap), y: row * (cellHeight + rowGap), width: cellWidth, height: cellHeight));

			column++;

			if (column >= _columns)
			{
				column = 0;
				row++;
			}
		}

		return arrangeSize;
	}

	// One cell's share of a length. An unbounded length stays unbounded, and a grid with no cell yet divides by one.
	private static double Share(double length, int count) => Math.Max(0, length) / Math.Max(1, count);

	private void UpdateRowsAndColumns()
	{
		_rows = Rows;
		_columns = Columns;
		_firstColumn = FirstColumn >= _columns ? 0 : FirstColumn;

		int slots = _firstColumn;

		foreach (UIElement child in InternalChildren)
		{
			if (PanelSpacing.TakesPlace(child))
				slots++;
		}

		if (_rows == 0)
		{
			_rows = _columns == 0 ? (int)Math.Ceiling(Math.Sqrt(slots)) : (slots + _columns - 1) / _columns;
			_columns = _columns == 0 ? _rows : _columns;
		}
		else if (_columns == 0)
		{
			_columns = (slots + _rows - 1) / _rows;
		}
	}
}
