using Avalonia.Media;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// The AvaloniaEdit binding of the shared <see cref="FindMatchRendererTestsBase"/> scenarios; it supplies the Avalonia
/// draw capture.
/// </summary>
[STATestClass]
public sealed class FindMatchRendererTests : FindMatchRendererTestsBase
{
	protected override DrawingGroup? Render(FindMatchRenderer renderer, TextView textView)
	{
		var drawing = new DrawingGroup();

		using (DrawingContext drawingContext = drawing.Open())
			renderer.Draw(textView, drawingContext);

		return drawing.Children.Count == 0 ? null : drawing;
	}
}
