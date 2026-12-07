using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

/// <summary>
/// Holds the three lookless controls of the drop indicator in the adorner layer over a control,
/// and places them in its coordinates.
/// </summary>
/// <remarks>
/// <para>
/// The adorner clips to the bounds of the control, so an item that is scrolled half out of view shows no line
/// outside the control, and it takes no pointer event. It exists while a drag is over the control.
/// </para>
/// <para>
/// The members belong to the UI thread.
/// </para>
/// </remarks>
internal sealed class DropAdorner : Adorner
{
	private readonly AdornerLayer _layer;
	private readonly VisualCollection _children;
	private readonly Dictionary<UIElement, Rect> _bounds = [];

	internal DropAdorner(UIElement adorned, AdornerLayer layer)
		: base(adorned)
	{
		_layer = layer;
		_children = new VisualCollection(this);

		IsHitTestVisible = false;
		ClipToBounds = true;

		foreach (UIElement child in new UIElement[] { Highlight, Line, Hint })
		{
			child.Visibility = Visibility.Collapsed;
			_ = _children.Add(child);
		}
	}

	/// <summary>The line between two items.</summary>
	internal DropLine Line { get; } = new();

	/// <summary>The highlight of the item or of the control that a drop lands inside.</summary>
	internal DropHighlight Highlight { get; } = new();

	/// <summary>The text beside the pointer.</summary>
	internal DropHint Hint { get; } = new();

	/// <summary>The distance from the top edge of the control to the hint where it was placed last, which a test reads.</summary>
	internal double HintTop { get; private set; }

	/// <inheritdoc/>
	protected override int VisualChildrenCount => _children.Count;

	/// <summary>Places the line along the edge of an item.</summary>
	/// <param name="left">
	/// The distance from the left edge of the control to the left edge of the line before it turns.
	/// </param>
	/// <param name="top">
	/// The distance from the top edge of the control to the top edge of the line before it turns.
	/// </param>
	/// <param name="length">The length of the line.</param>
	/// <param name="isVertical">
	/// Whether the line is turned a quarter around its middle, which a horizontal list needs.
	/// </param>
	internal void PlaceLine(double left, double top, double length, bool isVertical)
	{
		Line.RenderTransformOrigin = new Point(0.5, 0.5);
		Line.RenderTransform = isVertical ? new RotateTransform(90.0) : Transform.Identity;

		Place(Line, new Rect(x: left, y: top, width: Math.Max(0.0, length), height: Line.Thickness));
	}

	/// <summary>Places the highlight over an item or over the control.</summary>
	/// <param name="left">The distance from the left edge of the control.</param>
	/// <param name="top">The distance from the top edge of the control.</param>
	/// <param name="width">The width of the highlight.</param>
	/// <param name="height">The height of the highlight.</param>
	internal void PlaceHighlight(double left, double top, double width, double height) =>
		Place(Highlight, new Rect(x: left, y: top, width: Math.Max(0.0, width), height: Math.Max(0.0, height)));

	/// <summary>Places the text beside the pointer.</summary>
	/// <param name="text">The text that the hint shows beside the pointer.</param>
	/// <param name="effect">The effect a drop at the pointer would have.</param>
	/// <param name="left">The distance from the left edge of the control.</param>
	/// <param name="top">The distance from the top edge of the control.</param>
	/// <param name="aboveBottom">
	/// The distance from the top edge of the control to the lower edge of the hint when it does not fit below, so it lies
	/// above the pointer instead.
	/// </param>
	internal void PlaceHint(string text, TransferEffects effect, double left, double top, double aboveBottom)
	{
		Hint.Text = text;
		Hint.DropEffect = effect;

		// A collapsed element measures to nothing, so the hint shows before it is measured for its place.
		Hint.Visibility = Visibility.Visible;
		Hint.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

		// The hint stays inside the control, because the adorner clips to it.
		Size room = AdornedElement.RenderSize;

		if (top + Hint.DesiredSize.Height > room.Height)
			top = aboveBottom - Hint.DesiredSize.Height;

		HintTop = Math.Max(0.0, Math.Min(top, room.Height - Hint.DesiredSize.Height));

		Place(
			Hint,

			new Rect(
				x: Math.Max(0.0, Math.Min(left, room.Width - Hint.DesiredSize.Width)),
				y: HintTop,
				width: Hint.DesiredSize.Width,
				height: Hint.DesiredSize.Height
			)
		);
	}

	/// <summary>Hides the line.</summary>
	internal void HideLine() => Hide(Line);

	/// <summary>Hides the highlight.</summary>
	internal void HideHighlight() => Hide(Highlight);

	/// <summary>Hides the hint.</summary>
	internal void HideHint() => Hide(Hint);

	/// <summary>Takes the adorner out of its layer.</summary>
	internal void Close() => _layer.Remove(this);

	/// <inheritdoc/>
	protected override Visual GetVisualChild(int index) => _children[index];

	/// <inheritdoc/>
	protected override Size MeasureOverride(Size constraint)
	{
		foreach (UIElement child in _children.Cast<UIElement>())
		{
			if (_bounds.TryGetValue(child, out Rect bounds) && child.Visibility == Visibility.Visible)
				child.Measure(bounds.Size);
		}

		return AdornedElement.RenderSize;
	}

	/// <inheritdoc/>
	protected override Size ArrangeOverride(Size finalSize)
	{
		foreach (UIElement child in _children.Cast<UIElement>())
		{
			if (_bounds.TryGetValue(child, out Rect bounds) && child.Visibility == Visibility.Visible)
				child.Arrange(bounds);
		}

		return finalSize;
	}

	private void Place(UIElement child, Rect bounds)
	{
		_bounds[child] = bounds;

		child.Visibility = Visibility.Visible;

		InvalidateMeasure();
		InvalidateArrange();
	}

	private void Hide(UIElement child)
	{
		if (child.Visibility == Visibility.Collapsed)
			return;

		child.Visibility = Visibility.Collapsed;
		_ = _bounds.Remove(child);

		InvalidateArrange();
	}
}
