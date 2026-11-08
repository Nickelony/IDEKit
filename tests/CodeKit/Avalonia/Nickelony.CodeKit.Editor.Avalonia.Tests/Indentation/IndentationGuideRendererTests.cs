using Avalonia.Media;
using Avalonia.Media.Immutable;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Indentation;
using Pen = Avalonia.Media.IPen;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// The AvaloniaEdit binding of the shared <see cref="IndentationGuideRendererTestsBase"/> renderer scenarios; it supplies the draw-capture
/// and immutable-pen hooks.
/// </summary>
[AvaloniaTestClass]
public sealed class IndentationGuideRendererTests : IndentationGuideRendererTestsBase
{
	protected override DrawingGroup? Render(IndentationGuideRenderer renderer, TextView textView)
	{
		var drawing = new DrawingGroup();

		using (DrawingContext drawingContext = drawing.Open())
			renderer.Draw(textView, drawingContext);

		return drawing.Children.Count == 0 ? null : drawing;
	}

	protected override Pen CreatePen(Color color)
	{
		return new ImmutablePen(
			brush: new ImmutableSolidColorBrush(color.ToUInt32()),
			thickness: 1.0,
			dashStyle: null,
			lineCap: PenLineCap.Flat,
			lineJoin: PenLineJoin.Miter,
			miterLimit: 10.0
		);
	}
}
