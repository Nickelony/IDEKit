using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

/// <summary>
/// Holds the three lookless controls of the drop indicator in the adorner layer over a control,
/// and places them in its coordinates.
/// </summary>
/// <remarks>
/// <para>
/// The adorner layer arranges the adorner at the bounds of the control and clips it to them, so an item
/// that is scrolled half out of view shows no line outside the control, and the adorner takes no pointer event.
/// It exists while a drag is over the control.
/// </para>
/// <para>
/// The members belong to the UI thread.
/// </para>
/// </remarks>
internal sealed class DropAdorner : Canvas
{
	private readonly AdornerLayer _layer;
	private readonly Control _adorned;

	internal DropAdorner(Control adorned, AdornerLayer layer)
	{
		_layer = layer;
		_adorned = adorned;

		IsHitTestVisible = false;
		ClipToBounds = true;

		AdornerLayer.SetAdornedElement(this, adorned);

		foreach (Control child in new Control[] { Highlight, Line, Hint })
		{
			child.IsVisible = false;
			Children.Add(child);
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
		Line.RenderTransform = isVertical ? new RotateTransform(90.0) : null;
		Place(child: Line, left, top, width: Math.Max(0.0, length), height: double.NaN);
	}

	/// <summary>Places the highlight over an item or over the control.</summary>
	/// <param name="left">The distance from the left edge of the control.</param>
	/// <param name="top">The distance from the top edge of the control.</param>
	/// <param name="width">The width of the highlight.</param>
	/// <param name="height">The height of the highlight.</param>
	internal void PlaceHighlight(double left, double top, double width, double height) =>
		Place(child: Highlight, left, top, width: Math.Max(0.0, width), height: Math.Max(0.0, height));

	/// <summary>Places the text beside the pointer.</summary>
	/// <param name="text">The text.</param>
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

		// A hidden element measures to nothing, so the hint shows before it is measured for its place. It stays inside the control, because the
		// adorner layer clips to it.
		Hint.IsVisible = true;
		Hint.Measure(Size.Infinity);

		Size room = _adorned.Bounds.Size;
		Size wanted = Hint.DesiredSize;

		if (top + wanted.Height > room.Height)
			top = aboveBottom - wanted.Height;

		HintTop = Math.Max(0.0, Math.Min(top, room.Height - wanted.Height));

		Place(
			child: Hint,
			left: Math.Max(0.0, Math.Min(left, room.Width - wanted.Width)),
			top: HintTop,
			width: double.NaN,
			height: double.NaN
		);
	}

	/// <summary>Hides the line.</summary>
	internal void HideLine() => Line.IsVisible = false;

	/// <summary>Hides the highlight.</summary>
	internal void HideHighlight() => Highlight.IsVisible = false;

	/// <summary>Hides the hint.</summary>
	internal void HideHint() => Hint.IsVisible = false;

	/// <summary>Takes the adorner out of its layer.</summary>
	internal void Close() => _ = _layer.Children.Remove(this);

	private static void Place(Control child, double left, double top, double width, double height)
	{
		SetLeft(child, left);
		SetTop(child, top);

		child.Width = width;
		child.Height = height;
		child.IsVisible = true;
	}
}
