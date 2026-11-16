using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Toolkit.SpacedPanels.Wpf;

/// <summary>
/// A <see cref="DockPanel"/> with a gap between its docked children, measured and arranged as the Avalonia 12 dock
/// panel does.
/// </summary>
/// <remarks>
/// A gap follows each visible docked child, on its docked side,
/// so it lies between that child and everything docked after it, including the child that fills the rest.
/// When <see cref="DockPanel.LastChildFill"/> is <see langword="false"/>, the gap after the last visible child
/// on each axis is left out of the desired size. A collapsed child takes no gap.
/// </remarks>
public sealed class SpacedDockPanel : DockPanel
{
	/// <summary>Identifies the <see cref="HorizontalSpacing"/> dependency property.</summary>
	public static readonly DependencyProperty HorizontalSpacingProperty = PanelSpacing.Register(nameof(HorizontalSpacing), typeof(SpacedDockPanel));

	/// <summary>Identifies the <see cref="VerticalSpacing"/> dependency property.</summary>
	public static readonly DependencyProperty VerticalSpacingProperty = PanelSpacing.Register(nameof(VerticalSpacing), typeof(SpacedDockPanel));

	/// <summary>
	/// The gap after a child docked left or right, in device-independent pixels; defaults to <c>0</c>.
	/// </summary>
	public double HorizontalSpacing
	{
		get => (double)GetValue(HorizontalSpacingProperty);
		set => SetValue(HorizontalSpacingProperty, value);
	}

	/// <summary>
	/// The gap after a child docked top or bottom, in device-independent pixels; defaults to <c>0</c>.
	/// </summary>
	public double VerticalSpacing
	{
		get => (double)GetValue(VerticalSpacingProperty);
		set => SetValue(VerticalSpacingProperty, value);
	}

	/// <inheritdoc/>
	protected override Size MeasureOverride(Size constraint)
	{
		double horizontalGap = PanelSpacing.Resolve(this, HorizontalSpacing, horizontal: true);
		double verticalGap = PanelSpacing.Resolve(this, VerticalSpacing, horizontal: false);

		UIElementCollection children = InternalChildren;
		int dockedCount = LastChildFill ? children.Count - 1 : children.Count;

		double width = 0;
		double height = 0;
		double usedWidth = 0;
		double usedHeight = 0;

		bool anyHorizontal = false;
		bool anyVertical = false;

		for (int i = 0; i < dockedCount; i++)
		{
			UIElement child = children[i];

			child.Measure(new Size(Math.Max(0, constraint.Width - usedWidth), Math.Max(0, constraint.Height - usedHeight)));

			Size desired = child.DesiredSize;

			switch (GetDock(child))
			{
				case Dock.Left:
				case Dock.Right:
					height = Math.Max(height, usedHeight + desired.Height);

					if (PanelSpacing.TakesPlace(child))
					{
						usedWidth += horizontalGap;
						anyHorizontal = true;
					}

					usedWidth += desired.Width;
					break;

				case Dock.Top:
				case Dock.Bottom:
					width = Math.Max(width, usedWidth + desired.Width);

					if (PanelSpacing.TakesPlace(child))
					{
						usedHeight += verticalGap;
						anyVertical = true;
					}

					usedHeight += desired.Height;
					break;
			}
		}

		if (LastChildFill && children.Count > 0)
		{
			UIElement fill = children[^1];

			fill.Measure(new Size(Math.Max(0, constraint.Width - usedWidth), Math.Max(0, constraint.Height - usedHeight)));

			height = Math.Max(height, usedHeight + fill.DesiredSize.Height);
			width = Math.Max(width, usedWidth + fill.DesiredSize.Width);
			usedHeight += fill.DesiredSize.Height;
			usedWidth += fill.DesiredSize.Width;
		}
		else
		{
			if (anyHorizontal)
				usedWidth -= horizontalGap;

			if (anyVertical)
				usedHeight -= verticalGap;
		}

		return new Size(Math.Max(width, usedWidth), Math.Max(height, usedHeight));
	}

	/// <inheritdoc/>
	protected override Size ArrangeOverride(Size arrangeSize)
	{
		UIElementCollection children = InternalChildren;

		if (children.Count == 0)
			return arrangeSize;

		double horizontalGap = PanelSpacing.Resolve(this, HorizontalSpacing, horizontal: true);
		double verticalGap = PanelSpacing.Resolve(this, VerticalSpacing, horizontal: false);

		int dockedCount = LastChildFill ? children.Count - 1 : children.Count;

		double left = 0;
		double top = 0;
		double width = arrangeSize.Width;
		double height = arrangeSize.Height;

		for (int i = 0; i < dockedCount; i++)
		{
			UIElement child = children[i];

			if (!PanelSpacing.TakesPlace(child))
				continue;

			switch (GetDock(child))
			{
				case Dock.Left:
				{
					double length = Math.Min(child.DesiredSize.Width, width);

					child.Arrange(new Rect(x: left, y: top, width: length, height));

					left += length + horizontalGap;
					width = Math.Max(0, width - length - horizontalGap);

					break;
				}

				case Dock.Top:
				{
					double length = Math.Min(child.DesiredSize.Height, height);

					child.Arrange(new Rect(x: left, y: top, width, height: length));

					top += length + verticalGap;
					height = Math.Max(0, height - length - verticalGap);

					break;
				}

				case Dock.Right:
				{
					double length = Math.Min(child.DesiredSize.Width, width);

					child.Arrange(new Rect(x: left + width - length, y: top, width: length, height));

					width = Math.Max(0, width - length - horizontalGap);
					break;
				}

				case Dock.Bottom:
				{
					double length = Math.Min(child.DesiredSize.Height, height);

					child.Arrange(new Rect(x: left, y: top + height - length, width, height: length));

					height = Math.Max(0, height - length - verticalGap);
					break;
				}
			}
		}

		if (LastChildFill)
			children[^1].Arrange(new Rect(x: left, y: top, width, height));

		return arrangeSize;
	}
}
