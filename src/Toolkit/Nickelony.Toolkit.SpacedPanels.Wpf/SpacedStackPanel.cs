using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Toolkit.SpacedPanels.Wpf;

/// <summary>
/// A panel that stacks its children in one direction with a gap between the visible ones, measured and arranged
/// as the Avalonia 12 stack panel does.
/// </summary>
/// <remarks>
/// <para>
/// A child is measured with an unbounded length along the stacking direction, so a wrapping
/// child wraps at its own width and the stack asks for the room it needs. Across the direction, a child gets the larger
/// of the panel width and its own desired width.
/// </para>
/// <para>
/// The panel does not implement <see cref="System.Windows.Controls.Primitives.IScrollInfo"/>,
/// so a <see cref="ScrollViewer"/> scrolls it by pixels, and <see cref="ScrollViewer.CanContentScroll"/> has no effect
/// on it.
/// </para>
/// </remarks>
public sealed class SpacedStackPanel : Panel
{
	/// <summary>
	/// Identifies the <see cref="Orientation"/> dependency property, which is the one of <see cref="StackPanel"/>.
	/// </summary>
	public static readonly DependencyProperty OrientationProperty = StackPanel.OrientationProperty.AddOwner(
		typeof(SpacedStackPanel),
		new FrameworkPropertyMetadata(Orientation.Vertical, FrameworkPropertyMetadataOptions.AffectsMeasure)
	);

	/// <summary>Identifies the <see cref="Spacing"/> dependency property.</summary>
	public static readonly DependencyProperty SpacingProperty = PanelSpacing.Register(nameof(Spacing), typeof(SpacedStackPanel));

	/// <summary>
	/// The direction the children
	/// are stacked in; defaults to <see cref="System.Windows.Controls.Orientation.Vertical"/>.
	/// </summary>
	public Orientation Orientation
	{
		get => (Orientation)GetValue(OrientationProperty);
		set => SetValue(OrientationProperty, value);
	}

	/// <summary>
	/// The gap between two visible children, in device-independent pixels, and a negative value overlaps the children;
	/// defaults to <c>0</c>.
	/// </summary>
	public double Spacing
	{
		get => (double)GetValue(SpacingProperty);
		set => SetValue(SpacingProperty, value);
	}

	/// <inheritdoc/>
	protected override bool HasLogicalOrientation => true;

	/// <inheritdoc/>
	protected override Orientation LogicalOrientation => Orientation;

	/// <inheritdoc/>
	protected override Size MeasureOverride(Size availableSize)
	{
		bool horizontal = Orientation == Orientation.Horizontal;
		double spacing = PanelSpacing.Resolve(this, Spacing, horizontal);

		Size childConstraint = horizontal
			? new Size(double.PositiveInfinity, availableSize.Height)
			: new Size(availableSize.Width, double.PositiveInfinity);

		double along = 0;
		double across = 0;

		bool anyPlaced = false;

		foreach (UIElement child in InternalChildren)
		{
			child.Measure(childConstraint);

			if (PanelSpacing.TakesPlace(child))
			{
				if (anyPlaced)
					along += spacing;

				anyPlaced = true;
			}

			along += horizontal ? child.DesiredSize.Width : child.DesiredSize.Height;
			across = Math.Max(across, horizontal ? child.DesiredSize.Height : child.DesiredSize.Width);
		}

		return horizontal ? new Size(along, across) : new Size(across, along);
	}

	/// <inheritdoc/>
	protected override Size ArrangeOverride(Size finalSize)
	{
		bool horizontal = Orientation == Orientation.Horizontal;

		double spacing = PanelSpacing.Resolve(this, Spacing, horizontal);
		double offset = 0;

		foreach (UIElement child in InternalChildren)
		{
			if (!PanelSpacing.TakesPlace(child))
				continue;

			Size desired = child.DesiredSize;

			child.Arrange(
				horizontal
					? new Rect(x: offset, y: 0, width: desired.Width, height: Math.Max(finalSize.Height, desired.Height))
					: new Rect(x: 0, y: offset, width: Math.Max(finalSize.Width, desired.Width), height: desired.Height)
			);

			offset += (horizontal ? desired.Width : desired.Height) + spacing;
		}

		return finalSize;
	}
}
