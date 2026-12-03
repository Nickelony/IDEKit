using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Nickelony.CodeKit.Markdown.Wpf;

/// <summary>
/// A flow-document viewer that is as wide as its widest unwrapped line, up to the width it is given,
/// instead of always taking all of it.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="System.Windows.Documents.FlowDocument"/> has no natural width, so a viewer in a popup would always fill
/// its maximum width. The viewer measures the document at the full width, then searches for the narrowest width
/// at which the document is no taller: any narrower and a paragraph or a code block would wrap one more line.
/// </para>
/// <para>
/// The viewer keeps the full width in three cases:
/// </para>
/// <list type="bullet">
/// <item><description>The document reaches the height it is given, so it scrolls.</description></item>
/// <item><description>The viewer has no maximum width, so it fills its host.</description></item>
/// <item><description>A table widened the document beyond that width.</description></item>
/// </list>
/// <para>
/// The search stops at the narrowest width at which the widest table row still has room for its cells, because a table
/// that cannot wrap further stays as tall at any narrower width, and the search would shrink the viewer to nothing.
/// </para>
/// </remarks>
internal sealed class ContentSizedFlowDocumentScrollViewer : FlowDocumentScrollViewer
{
	// A pixel of slack absorbs the rounding of the layout, and ten halvings narrow a 1,000-pixel range to that pixel.
	private const double HeightTolerance = 0.5;
	private const int MaxSearchSteps = 10;

	// The cell padding and border of a table column, plus a pixel for a glyph: a column that wraps no further stays about this wide.
	private const double MinTableColumnWidth = 14.0;

	/// <inheritdoc/>
	protected override Size MeasureOverride(Size constraint)
	{
		Size full = base.MeasureOverride(constraint);

		// An unbounded maximum width lets the host stretch the viewer, and content as tall as the room it has may scroll, where a narrower
		// width would not show as a taller viewer; either keeps the full width.
		if (double.IsInfinity(MaxWidth) || full.Height <= 0.0 || full.Height >= Math.Min(MaxHeight, constraint.Height) - HeightTolerance)
			return full;

		double narrowestWidth = GetNarrowestTableWidth();

		if (Document is { MinPageWidth: > 0.0 } || narrowestWidth >= constraint.Width)
			return full;

		double narrowTooFar = narrowestWidth;
		double wideEnough = constraint.Width;

		for (int step = 0; step < MaxSearchSteps && wideEnough - narrowTooFar > 1.0; step++)
		{
			double width = (narrowTooFar + wideEnough) / 2.0;

			if (base.MeasureOverride(new Size(width, constraint.Height)).Height > full.Height + HeightTolerance)
				narrowTooFar = width;
			else
				wideEnough = width;
		}

		double contentWidth = Math.Min(constraint.Width, Math.Ceiling(wideEnough));
		Size fitted = base.MeasureOverride(new Size(contentWidth, constraint.Height));

		return new Size(contentWidth, fitted.Height);
	}

	private double GetNarrowestTableWidth()
	{
		int widestRow = Document is null ? 0 : GetWidestTableRowCellCount(Document);
		return widestRow * MinTableColumnWidth;
	}

	// The cell count of the widest row among the tables of the document, which sit among its blocks, list items and sections.
	private static int GetWidestTableRowCellCount(DependencyObject parent)
	{
		int widest = 0;

		foreach (object child in LogicalTreeHelper.GetChildren(parent))
		{
			widest = child switch
			{
				Table table => Math.Max(
					widest,
					table.RowGroups.SelectMany(group => group.Rows).Select(row => row.Cells.Count).DefaultIfEmpty(0).Max()
				),

				Paragraph => widest,
				DependencyObject nested => Math.Max(widest, GetWidestTableRowCellCount(nested)),
				_ => widest,
			};
		}

		return widest;
	}
}
