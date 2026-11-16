using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// The AvalonEdit binding of the shared <see cref="FindMatchRendererTestsBase"/> scenarios; it supplies the WPF
/// draw capture.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class FindMatchRendererTests : FindMatchRendererTestsBase
{
	protected override DrawingGroup? Render(FindMatchRenderer renderer, TextView textView)
	{
		var visual = new DrawingVisual();

		using (DrawingContext drawingContext = visual.RenderOpen())
			renderer.Draw(textView, drawingContext);

		return visual.Drawing;
	}
}
