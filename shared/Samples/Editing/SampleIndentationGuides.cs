#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Indentation;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Indentation;
using Nickelony.CodeKit.Editor.Wpf.Themes;
#endif

namespace Nickelony.Samples;

/// <summary>Shows the indentation guides of one editor, with the guide of the caret's scope marked, in the colors of the active theme.</summary>
internal sealed class SampleIndentationGuides : IDisposable
{
	private readonly TextEditor _editor;
	private readonly IndentationGuideRenderer _renderer;

	/// <param name="editor">The editor control whose text view shows the guides.</param>
	internal SampleIndentationGuides(TextEditor editor)
	{
		_editor = editor;
		_renderer = new IndentationGuideRenderer(editor.TextArea);

		editor.TextArea.TextView.BackgroundRenderers.Add(_renderer);
	}

	/// <summary>Gives the guides the colors of the theme.</summary>
	internal void ApplyTheme(SampleTheme theme)
	{
		SampleVisualPalettes.Create(theme).Apply(_renderer);

		// A pen assigned to the renderer does not redraw the view.
		_editor.TextArea.TextView.Redraw();
	}

	public void Dispose()
	{
		_editor.TextArea.TextView.BackgroundRenderers.Remove(_renderer);
		_renderer.Dispose();
	}
}
