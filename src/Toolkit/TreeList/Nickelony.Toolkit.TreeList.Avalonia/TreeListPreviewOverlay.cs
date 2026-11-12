using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.TreeList.Avalonia;

/// <summary>
/// The drag preview drawn as a layer inside the window of the list, for a system that lets no application place a window of its own.
/// </summary>
/// <remarks>
/// A client of native Wayland can neither place a window nor read the pointer outside its own surfaces, so the preview follows the pointer
/// over the window of the list and nowhere else. It sits in the overlay layer of the window, where it covers the list without taking a pointer event.
/// </remarks>
internal sealed class TreeListPreviewOverlay
{
	/// <summary>The distance between the pointer and the preview, in pixels.</summary>
	internal const double Offset = 16.0;

	private const string WaylandNamespace = "Avalonia.Wayland";

	private readonly TopLevel _topLevel;
	private readonly OverlayLayer _layer;
	private readonly Border _frame;

	private TreeListPreviewOverlay(TopLevel topLevel, OverlayLayer layer, Border frame)
	{
		_topLevel = topLevel;
		_layer = layer;
		_frame = frame;
	}

	/// <summary>The frame that draws the preview, which a test reads the place of.</summary>
	internal Border Frame => _frame;

	/// <summary>
	/// Tells whether a window system takes the overlay in place of a window, from the namespace of its implementation of a top-level.
	/// </summary>
	/// <param name="platformNamespace">
	/// The namespace of the platform implementation of the window, or <see langword="null"/> when there is none.
	/// </param>
	/// <returns><see langword="true"/> for the native Wayland platform, which places no window of an application.</returns>
	internal static bool IsNeededFor(string? platformNamespace) =>
		platformNamespace is not null && platformNamespace.StartsWith(WaylandNamespace, StringComparison.Ordinal);

	/// <summary>Adds the preview to the overlay layer of the window that holds an element.</summary>
	/// <param name="owner">The element that starts the drag.</param>
	/// <param name="frame">The frame that draws the preview.</param>
	/// <returns>The overlay, or <see langword="null"/> when the element is in no window or its window has no overlay layer.</returns>
	internal static TreeListPreviewOverlay? Open(Element owner, Border frame)
	{
		if (TopLevel.GetTopLevel(owner) is not { } top || OverlayLayer.GetOverlayLayer(top) is not { } layer)
			return null;

		frame.IsHitTestVisible = false;
		frame.IsVisible = false;

		layer.Children.Add(frame);
		return new TreeListPreviewOverlay(top, layer, frame);
	}

	/// <summary>Places the preview beside a position on the screen, and shows it from the first call on.</summary>
	/// <param name="screenX">The horizontal position, in the pixels of the screen.</param>
	/// <param name="screenY">The vertical position, in the pixels of the screen.</param>
	internal void Move(double screenX, double screenY)
	{
		Point client = _topLevel.PointToClient(new PixelPoint((int)screenX, (int)screenY));

		Canvas.SetLeft(_frame, client.X + Offset);
		Canvas.SetTop(_frame, client.Y + Offset);

		_frame.IsVisible = true;
	}

	/// <summary>Takes the preview out of the layer.</summary>
	internal void Close() => _ = _layer.Children.Remove(_frame);
}
