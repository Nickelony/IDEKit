using Avalonia.Media;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.CharacterMarks;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// The AvaloniaEdit binding of the shared <see cref="CharacterMarkRendererTestsBase"/> renderer scenarios;
/// it supplies the draw capture.
/// </summary>
[AvaloniaTestClass]
public sealed class CharacterMarkRendererTests : CharacterMarkRendererTestsBase
{
	protected override DrawingGroup? Render(CharacterMarkRenderer renderer, TextView textView)
	{
		var drawing = new DrawingGroup();

		using (DrawingContext drawingContext = drawing.Open())
			renderer.Draw(textView, drawingContext);

		return drawing.Children.Count == 0 ? null : drawing;
	}
}
