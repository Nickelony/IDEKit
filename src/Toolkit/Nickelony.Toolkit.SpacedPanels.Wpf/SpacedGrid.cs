using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nickelony.Toolkit.SpacedPanels.Wpf;

/// <summary>
/// A <see cref="Grid"/> with a gap between its rows and between its columns, named and sized as the spacing
/// of the Avalonia 12 grid.
/// </summary>
/// <remarks>
/// <para>
/// The grid hands
/// the base <see cref="Grid"/> the room left after the gaps, lets it size the tracks, and moves each child by the gaps
/// in front of it, so <see cref="DefinitionBase.SharedSizeGroup"/> and <see cref="GridSplitter"/> keep working
/// and no spacer row or column is added.
/// </para>
/// <para>
/// A child that spans several tracks is measured without the gaps it spans,
/// so it can ask for up to (span - 1) times the spacing less than the Avalonia grid gives it: two Auto columns
/// of 50 under a 200 wide child that spans both, with a spacing of 10, measure 210 wide here and 200 wide in Avalonia.
/// <see cref="ColumnDefinition.Offset"/> and <see cref="Grid.ShowGridLines"/> ignore the gaps.
/// </para>
/// </remarks>
public sealed class SpacedGrid : Grid
{
	/// <summary>Identifies the <see cref="RowSpacing"/> dependency property.</summary>
	public static readonly DependencyProperty RowSpacingProperty = PanelSpacing.Register(nameof(RowSpacing), typeof(SpacedGrid));

	/// <summary>Identifies the <see cref="ColumnSpacing"/> dependency property.</summary>
	public static readonly DependencyProperty ColumnSpacingProperty = PanelSpacing.Register(nameof(ColumnSpacing), typeof(SpacedGrid));

	// While a grid lets the base Grid arrange its children at the unspaced positions, every spaced grid below it skips its own arrange, because the
	// real pass arranges it again at the spaced position and each such nested pass would otherwise double the work of every level.
	[ThreadStatic]
	private static int s_unspacedPassDepth;

	[ThreadStatic]
	private static List<SpacedGrid>? s_skippedGrids;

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

	/// <summary>
	/// The column definitions of the grid, which XAML can also set from a string in the grammar of the Avalonia
	/// 12 grid.
	/// </summary>
	/// <remarks>
	/// <c>ColumnDefinitions="Auto,*,2*,32"</c> replaces the definitions that are there, and the element
	/// form <c>&lt;Grid.ColumnDefinitions&gt;</c> and <see cref="Grid.ColumnDefinitions"/> in code keep working
	/// on the same collection.
	/// </remarks>
	[TypeConverter(typeof(ColumnDefinitionsConverter))]
	public new ColumnDefinitionCollection ColumnDefinitions
	{
		get => base.ColumnDefinitions;
		set =>
			CopyDefinitions(
				value,
				base.ColumnDefinitions,

				source => new ColumnDefinition
				{
					Width = source.Width,
					MinWidth = source.MinWidth,
					MaxWidth = source.MaxWidth,
					SharedSizeGroup = source.SharedSizeGroup,
				}
			);
	}

	/// <summary>
	/// The row definitions of the grid, which XAML can also set from a string in the grammar of the Avalonia 12 grid.
	/// </summary>
	/// <remarks>
	/// <c>RowDefinitions="Auto,*"</c> replaces the definitions that are there, and the element
	/// form <c>&lt;Grid.RowDefinitions&gt;</c> and <see cref="Grid.RowDefinitions"/> in code keep working
	/// on the same collection.
	/// </remarks>
	[TypeConverter(typeof(RowDefinitionsConverter))]
	public new RowDefinitionCollection RowDefinitions
	{
		get => base.RowDefinitions;
		set =>
			CopyDefinitions(
				value,
				base.RowDefinitions,

				source => new RowDefinition
				{
					Height = source.Height,
					MinHeight = source.MinHeight,
					MaxHeight = source.MaxHeight,
					SharedSizeGroup = source.SharedSizeGroup,
				}
			);
	}

	/// <inheritdoc/>
	protected override Size MeasureOverride(Size constraint)
	{
		(double rowGap, double columnGap) = ResolveGaps();

		double totalRows = TotalSpacing(RowDefinitions.Count, rowGap);
		double totalColumns = TotalSpacing(ColumnDefinitions.Count, columnGap);

		Size baseSize = base.MeasureOverride(new Size(Reduce(constraint.Width, totalColumns), Reduce(constraint.Height, totalRows)));

		return new Size(Math.Max(0, baseSize.Width + totalColumns), Math.Max(0, baseSize.Height + totalRows));
	}

	/// <inheritdoc/>
	protected override Size ArrangeOverride(Size arrangeSize)
	{
		if (s_unspacedPassDepth > 0)
		{
			(s_skippedGrids ??= []).Add(this);
			return arrangeSize;
		}

		(double rowGap, double columnGap) = ResolveGaps();

		int rows = RowDefinitions.Count;
		int columns = ColumnDefinitions.Count;

		double totalRows = TotalSpacing(rows, rowGap);
		double totalColumns = TotalSpacing(columns, columnGap);

		Size unspacedSize = new(Math.Max(0, arrangeSize.Width - totalColumns), Math.Max(0, arrangeSize.Height - totalRows));

		s_unspacedPassDepth++;

		try
		{
			base.ArrangeOverride(unspacedSize);
		}
		finally
		{
			s_unspacedPassDepth--;
		}

		List<SpacedGrid>? skipped = s_skippedGrids;
		s_skippedGrids = null;

		if (skipped is not null)
		{
			foreach (SpacedGrid grid in skipped)
				InvalidateArrangeBetween(grid, this);
		}

		foreach (UIElement child in InternalChildren)
		{
			int row = Math.Min(GetRow(child), Math.Max(0, rows - 1));
			int column = Math.Min(GetColumn(child), Math.Max(0, columns - 1));
			int lastRow = row + Math.Max(1, Math.Min(GetRowSpan(child), Math.Max(1, rows) - row)) - 1;
			int lastColumn = column + Math.Max(1, Math.Min(GetColumnSpan(child), Math.Max(1, columns) - column)) - 1;

			(double x, double width) = columns == 0 ? (0, unspacedSize.Width) : ColumnExtent(column, lastColumn, columnGap);
			(double y, double height) = rows == 0 ? (0, unspacedSize.Height) : RowExtent(row, lastRow, rowGap);

			child.Arrange(new Rect(x, y, width, height));
		}

		return arrangeSize;
	}

	// The offsets and the actual lengths of the definitions are the unspaced layout of the base grid, so each gap in front of a track is added to
	// them by the index of the track.
	private (double Start, double Length) ColumnExtent(int first, int last, double gap)
	{
		ColumnDefinition start = ColumnDefinitions[first];
		ColumnDefinition end = ColumnDefinitions[last];

		return (start.Offset + (first * gap), Math.Max(0, end.Offset + end.ActualWidth - start.Offset + ((last - first) * gap)));
	}

	private (double Start, double Length) RowExtent(int first, int last, double gap)
	{
		RowDefinition start = RowDefinitions[first];
		RowDefinition end = RowDefinitions[last];

		return (start.Offset + (first * gap), Math.Max(0, end.Offset + end.ActualHeight - start.Offset + ((last - first) * gap)));
	}

	private static void CopyDefinitions<TDefinition>(IList<TDefinition> source, IList<TDefinition> target, Func<TDefinition, TDefinition> copy)
	{
		if (ReferenceEquals(source, target))
			return;

		TDefinition[] copies = [.. source.Select(copy)];

		target.Clear();

		foreach (TDefinition definition in copies)
			target.Add(definition);
	}

	private static double TotalSpacing(int definitionCount, double gap) => Math.Max(0, definitionCount - 1) * gap;

	private static double Reduce(double length, double total) => double.IsInfinity(length) ? length : Math.Max(0, length - total);

	private static void InvalidateArrangeBetween(SpacedGrid skipped, SpacedGrid owner)
	{
		for (DependencyObject? node = skipped; node is not null && node != owner; node = VisualTreeHelper.GetParent(node))
			(node as UIElement)?.InvalidateArrange();
	}

	private (double RowGap, double ColumnGap) ResolveGaps() =>
		(PanelSpacing.Resolve(this, RowSpacing, horizontal: false), PanelSpacing.Resolve(this, ColumnSpacing, horizontal: true));
}
