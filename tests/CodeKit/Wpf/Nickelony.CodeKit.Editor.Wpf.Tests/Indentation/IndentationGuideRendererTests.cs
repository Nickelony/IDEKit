using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Indentation;
using Pen = System.Windows.Media.Pen;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// The AvalonEdit binding of the shared <see cref="IndentationGuideRendererTestsBase"/> renderer scenarios; it supplies the WPF draw-capture
/// and frozen-pen hooks.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class IndentationGuideRendererTests : IndentationGuideRendererTestsBase
{
	protected override DrawingGroup? Render(IndentationGuideRenderer renderer, TextView textView)
	{
		var visual = new DrawingVisual();

		using (DrawingContext drawingContext = visual.RenderOpen())
			renderer.Draw(textView, drawingContext);

		return visual.Drawing;
	}

	protected override Pen CreatePen(Color color)
	{
		var brush = new SolidColorBrush(color);
		brush.Freeze();

		var pen = new Pen(brush, 1.0);
		pen.Freeze();

		return pen;
	}
}
