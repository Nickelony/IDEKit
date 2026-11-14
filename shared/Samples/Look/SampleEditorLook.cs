#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Gutter;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Gutter;
using Nickelony.CodeKit.Editor.Wpf.Themes;
#endif // AVALONIAEDIT

namespace Nickelony.Samples;

/// <summary>
/// Gives one editor the look of a modern code editor, and takes it off again so that the engine's own look can be compared.
/// </summary>
/// <remarks>
/// The library gives every editor that <c>EditorSurface.ApplyStyle</c> styled its selection, its current line and its scroll bars, and its
/// default line height. The look adds what stays with a host: the gutter call, two options of the engine, a caret that glides, wheel scrolling that
/// eases and a mark on the other occurrences of the selection, and it follows the theme the session applies.
/// </remarks>
internal sealed class SampleEditorLook : IDisposable
{
	private readonly TextEditor _editor;

	private SampleTheme _theme;
	private bool _isModern;

	private IDisposable? _gutter;

	private SampleSmoothCaret? _caret;
	private SampleSmoothScroll? _smoothScroll;
	private SampleSelectionHighlight? _selectionHighlight;

	// The engine's own values, which turning the look off puts back.
	private bool _classicHighlightCurrentLine;
	private bool _classicAllowScrollBelowDocument;

	/// <param name="editor">The editor control the look applies to.</param>
	/// <param name="theme">The theme that colors the caret and the marks of the selection.</param>
	internal SampleEditorLook(TextEditor editor, SampleTheme theme)
	{
		_editor = editor;
		_theme = theme;
	}

	/// <summary>Whether the modern look is on; turning it off puts back what the engine drew by itself.</summary>
	internal bool IsModern
	{
		get => _isModern;
		set
		{
			if (_isModern == value)
				return;

			_isModern = value;

			if (value)
				Apply();
			else
				Revert();
		}
	}

	/// <summary>Moves the look to the colors of a theme.</summary>
	internal void ApplyTheme(SampleTheme theme)
	{
		_theme = theme;

		if (_isModern)
			ApplyColors();
	}

	public void Dispose()
	{
		if (_isModern)
			Revert();

		_isModern = false;
	}

	private void Apply()
	{
		// The line height of the style of the editor, which Monaco and Visual Studio Code give a line on Windows, replaces the height the engine chose.
		_editor.ClearValue(EditorSurface.LineHeightRatioProperty);

		_gutter = EditorGutter.Apply(_editor);

		_classicHighlightCurrentLine = _editor.Options.HighlightCurrentLine;
		_editor.Options.HighlightCurrentLine = true;

		_classicAllowScrollBelowDocument = _editor.Options.AllowScrollBelowDocument;
		_editor.Options.AllowScrollBelowDocument = true;

		_caret = new SampleSmoothCaret(_editor);
		_smoothScroll = new SampleSmoothScroll(_editor);
		_selectionHighlight = new SampleSelectionHighlight(_editor);

		ApplyColors();
	}

	private void Revert()
	{
		_selectionHighlight?.Dispose();
		_smoothScroll?.Dispose();
		_caret?.Dispose();

		_selectionHighlight = null;
		_smoothScroll = null;
		_caret = null;

		_editor.Options.AllowScrollBelowDocument = _classicAllowScrollBelowDocument;
		_editor.Options.HighlightCurrentLine = _classicHighlightCurrentLine;

		_gutter?.Dispose();
		_gutter = null;

		EditorSurface.SetLineHeightRatio(_editor, 0.0);
	}

	private void ApplyColors()
	{
		_caret?.ApplyTheme(_theme);
		_selectionHighlight?.ApplyTheme(_theme);
	}
}
