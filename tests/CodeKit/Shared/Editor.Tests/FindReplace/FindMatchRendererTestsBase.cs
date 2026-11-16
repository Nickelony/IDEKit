using Nickelony.CodeKit.Editor.FindReplace;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// The shared <see cref="FindMatchRenderer"/> scenarios that run identically across the editor bindings.
/// </summary>
/// <remarks>
/// A binding supplies the draw capture, because the engines record a draw pass differently.
/// </remarks>
public abstract class FindMatchRendererTestsBase
{
	/// <summary>Runs the renderer's draw pass into a captured drawing.</summary>
	/// <returns>The captured drawing, or <see langword="null"/> when nothing was drawn.</returns>
	protected abstract DrawingGroup? Render(FindMatchRenderer renderer, TextView textView);

	[TestMethod]
	public void Draw_PaintsOneRectanglePerMatchAndMarksTheCurrentOne()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("foo bar foo\nbaz foo");
		using HostWindow _ = hostWindow;

		var controller = new FindController { Text = editor.Text };
		var renderer = new FindMatchRenderer(controller, editor.TextArea.TextView);

		controller.Query = new FindQuery("foo");
		controller.MoveToNext(new Nickelony.CodeKit.Text.TextRange(0, 0));
		editor.TextArea.TextView.EnsureVisualLines();

		DrawingGroup? drawing = Render(renderer, editor.TextArea.TextView);

		Assert.IsNotNull(drawing);
		Assert.HasCount(3, drawing.Children);
		Assert.AreSame(renderer.CurrentMatchBrush, ((GeometryDrawing)drawing.Children[0]).Brush);
		Assert.AreSame(renderer.MatchBrush, ((GeometryDrawing)drawing.Children[1]).Brush);
		Assert.AreSame(renderer.MatchBrush, ((GeometryDrawing)drawing.Children[2]).Brush);
	}

	[TestMethod]
	public void Draw_PaintsOnlyTheMatchesOfTheVisibleLines()
	{
		string text = string.Join("\r\n", Enumerable.Repeat("foo", 600));
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(text);

		using HostWindow _ = hostWindow;

		var controller = new FindController { Text = editor.Text };
		var renderer = new FindMatchRenderer(controller, editor.TextArea.TextView);

		controller.Query = new FindQuery("foo");
		editor.TextArea.TextView.EnsureVisualLines();

		DrawingGroup? drawing = Render(renderer, editor.TextArea.TextView);

		Assert.IsNotNull(drawing);
		Assert.IsGreaterThan(0, drawing.Children.Count);
		Assert.IsLessThan(controller.Matches.Count, drawing.Children.Count);
	}

	[TestMethod]
	public void Draw_WithNoMatches_DrawsNothing()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("foo");
		using HostWindow _ = hostWindow;

		var controller = new FindController { Text = editor.Text };
		var renderer = new FindMatchRenderer(controller, editor.TextArea.TextView);

		controller.Query = new FindQuery("zzz");
		editor.TextArea.TextView.EnsureVisualLines();

		Assert.IsNull(Render(renderer, editor.TextArea.TextView));
	}

	[TestMethod]
	public void Constructor_RejectsANullArgument()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new FindMatchRenderer(null!, new TextView()));
		Assert.ThrowsExactly<ArgumentNullException>(() => new FindMatchRenderer(new FindController(), null!));
	}
}
