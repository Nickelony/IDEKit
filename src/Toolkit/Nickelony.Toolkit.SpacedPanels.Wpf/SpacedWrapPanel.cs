using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Toolkit.SpacedPanels.Wpf;

/// <summary>
/// A <see cref="WrapPanel"/> with a gap between the items of a line and between the lines, measured and arranged
/// as the Avalonia 12 wrap panel does.
/// </summary>
/// <remarks>
/// A collapsed item takes no gap. An item that would end past the room of the line, by more than a rounding error,
/// starts the next line. The panel has no counterpart of the Avalonia <c>ItemsAlignment</c>;
/// items start at the beginning of their line.
/// </remarks>
public sealed class SpacedWrapPanel : WrapPanel
{
	private const double LayoutRoundingEpsilon = 1.53E-06;

	/// <summary>Identifies the <see cref="ItemSpacing"/> dependency property.</summary>
	public static readonly DependencyProperty ItemSpacingProperty = PanelSpacing.Register(nameof(ItemSpacing), typeof(SpacedWrapPanel));

	/// <summary>Identifies the <see cref="LineSpacing"/> dependency property.</summary>
	public static readonly DependencyProperty LineSpacingProperty = PanelSpacing.Register(nameof(LineSpacing), typeof(SpacedWrapPanel));

	/// <summary>
	/// The gap between two items of a line, along the orientation, in device-independent pixels; defaults to <c>0</c>.
	/// </summary>
	public double ItemSpacing
	{
		get => (double)GetValue(ItemSpacingProperty);
		set => SetValue(ItemSpacingProperty, value);
	}

	/// <summary>
	/// The gap between two lines, across the orientation, in device-independent pixels; defaults to <c>0</c>.
	/// </summary>
	public double LineSpacing
	{
		get => (double)GetValue(LineSpacingProperty);
		set => SetValue(LineSpacingProperty, value);
	}

	/// <inheritdoc/>
	protected override Size MeasureOverride(Size constraint)
	{
		bool horizontal = Orientation == Orientation.Horizontal;

		double itemGap = PanelSpacing.Resolve(this, ItemSpacing, horizontal);
		double lineGap = PanelSpacing.Resolve(this, LineSpacing, !horizontal);
		double limit = horizontal ? constraint.Width : constraint.Height;

		Size childConstraint = new(double.IsNaN(ItemWidth) ? constraint.Width : ItemWidth, double.IsNaN(ItemHeight) ? constraint.Height : ItemHeight);

		double panelAlong = 0;
		double panelAcross = 0;
		double lineAlong = 0;
		double lineAcross = 0;

		bool itemInLine = false;
		bool lineBefore = false;

		foreach (UIElement child in InternalChildren)
		{
			child.Measure(childConstraint);

			(double along, double across) = ItemSize(child, horizontal);
			bool placed = PanelSpacing.TakesPlace(child);
			double gap = itemInLine && placed ? itemGap : 0;

			if (ExceedsLimit(lineAlong + along + gap, limit))
			{
				panelAlong = Math.Max(lineAlong, panelAlong);
				panelAcross += lineAcross + (lineBefore ? lineGap : 0);
				lineAlong = along;
				lineAcross = across;
				itemInLine = placed;
				lineBefore = true;
			}
			else
			{
				lineAlong += along + gap;
				lineAcross = Math.Max(lineAcross, across);
				itemInLine |= placed;
			}
		}

		panelAlong = Math.Max(lineAlong, panelAlong);
		panelAcross += lineAcross + (lineBefore ? lineGap : 0);

		return horizontal ? new Size(panelAlong, panelAcross) : new Size(panelAcross, panelAlong);
	}

	/// <inheritdoc/>
	protected override Size ArrangeOverride(Size finalSize)
	{
		bool horizontal = Orientation == Orientation.Horizontal;

		double itemGap = PanelSpacing.Resolve(this, ItemSpacing, horizontal);
		double lineGap = PanelSpacing.Resolve(this, LineSpacing, !horizontal);
		double limit = horizontal ? finalSize.Width : finalSize.Height;

		UIElementCollection children = InternalChildren;

		double lineStart = 0;
		double lineAlong = 0;
		double lineAcross = 0;

		int firstInLine = 0;

		bool itemInLine = false;
		bool lineBefore = false;

		for (int i = 0; i < children.Count; i++)
		{
			(double along, double across) = ItemSize(children[i], horizontal);
			bool placed = PanelSpacing.TakesPlace(children[i]);
			double gap = itemInLine && placed ? itemGap : 0;

			if (ExceedsLimit(lineAlong + along + gap, limit))
			{
				lineStart += lineBefore ? lineGap : 0;
				ArrangeLine(first: firstInLine, end: i, across: lineStart, lineSize: lineAcross);

				lineStart += lineAcross;
				lineAlong = along;
				lineAcross = across;
				firstInLine = i;
				itemInLine = placed;
				lineBefore = true;
			}
			else
			{
				lineAlong += along + gap;
				lineAcross = Math.Max(lineAcross, across);
				itemInLine |= placed;
			}
		}

		if (firstInLine < children.Count)
		{
			lineStart += lineBefore ? lineGap : 0;
			ArrangeLine(first: firstInLine, end: children.Count, across: lineStart, lineSize: lineAcross);
		}

		return finalSize;

		void ArrangeLine(int first, int end, double across, double lineSize)
		{
			double along = 0;

			for (int i = first; i < end; i++)
			{
				double itemAlong = ItemSize(children[i], horizontal).Along;

				children[i]
					.Arrange(
						horizontal
							? new Rect(x: along, y: across, width: itemAlong, height: lineSize)
							: new Rect(x: across, y: along, width: lineSize, height: itemAlong)
					);

				along += itemAlong + (PanelSpacing.TakesPlace(children[i]) ? itemGap : 0);
			}
		}
	}

	// The length of an item along the orientation and across it: the fixed ItemWidth or ItemHeight where one is set, otherwise the desired size.
	private (double Along, double Across) ItemSize(UIElement child, bool horizontal)
	{
		double width = double.IsNaN(ItemWidth) ? child.DesiredSize.Width : ItemWidth;
		double height = double.IsNaN(ItemHeight) ? child.DesiredSize.Height : ItemHeight;

		return horizontal ? (width, height) : (height, width);
	}

	private bool ExceedsLimit(double length, double limit)
	{
		if (!(length > limit))
			return false;

		if (UseLayoutRounding)
			return length - limit > LayoutRoundingEpsilon;

		return Math.Abs(length - limit) >= (Math.Abs(length) + Math.Abs(limit) + 10) * 2.220446049250313E-16;
	}
}
