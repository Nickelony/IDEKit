#if AVALONIA
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit.Rendering;

namespace Nickelony.CodeKit.Editor.Avalonia.Diagnostics;

#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;

namespace Nickelony.CodeKit.Editor.Wpf.Diagnostics;

#endif // AVALONIA

/// <summary>
/// A text-view layer that draws the underlines of a <see cref="DiagnosticsRenderer"/> above the selection layer.
/// </summary>
/// <remarks>
/// The engines draw the selection after the background renderers of its own layer, so a renderer in that layer
/// is covered by an opaque selection. The layer repaints when the view scrolls or lays out its lines again,
/// and it takes no pointer input.
/// </remarks>
internal sealed class DiagnosticsOverlay :
#if AVALONIA
	Control,
#else
	FrameworkElement,
#endif // AVALONIA
	IDisposable
{
	private readonly TextView _textView;
	private readonly Action<TextView, DrawingContext> _draw;

	/// <param name="textView">The view whose scroll and layout the layer follows.</param>
	/// <param name="draw">Draws the underlines into the context of a render pass.</param>
	internal DiagnosticsOverlay(TextView textView, Action<TextView, DrawingContext> draw)
	{
		_textView = textView;
		_draw = draw;

		IsHitTestVisible = false;

		_textView.ScrollOffsetChanged += HandleViewChanged;
		_textView.VisualLinesChanged += HandleViewChanged;
	}

	/// <summary>Removes the subscriptions to the view.</summary>
	public void Dispose()
	{
		_textView.ScrollOffsetChanged -= HandleViewChanged;
		_textView.VisualLinesChanged -= HandleViewChanged;
	}

#if AVALONIA
	/// <inheritdoc/>
	public override void Render(DrawingContext context) => _draw(_textView, context);
#else
	/// <inheritdoc/>
	protected override void OnRender(DrawingContext drawingContext) => _draw(_textView, drawingContext);
#endif // AVALONIA

	private void HandleViewChanged(object? sender, EventArgs e) => InvalidateVisual();
}
