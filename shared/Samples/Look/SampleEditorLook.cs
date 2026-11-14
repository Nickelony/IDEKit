using Nickelony.CodeKit.Editor.Media;
#if AVALONIAEDIT
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Gutter;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using EngineBrush = Avalonia.Media.IBrush;
#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Gutter;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Themes;
using EngineBrush = System.Windows.Media.Brush;
#endif // AVALONIAEDIT

namespace Nickelony.Samples;

/// <summary>
/// Gives one editor the look of a modern code editor, and takes it off again so that the engine's own look can be compared.
/// </summary>
/// <remarks>
/// The line height and the gutter are calls of the library. The rest is a property of the engine control, a margin, a text-view layer or a
/// resource of the editor; nothing reaches into the engine's internals. The look follows the theme the session applies.
/// </remarks>
internal sealed class SampleEditorLook : IDisposable
{
	/// <summary>The height of a line as a multiple of the font size, which Monaco and Visual Studio Code use on Windows.</summary>
	private const double LineHeightRatio = 1.35;

	private const double SelectionCornerRadius = 3.0;

	private readonly TextEditor _editor;
	private readonly TextArea _textArea;

	private SampleTheme _theme;
	private bool _isModern;

	private IDisposable? _gutter;

	private SampleScrollBars? _scrollBars;
	private SampleFadingFoldMargins? _foldChevrons;
	private SampleSmoothCaret? _caret;
	private SampleSmoothScroll? _smoothScroll;
	private SampleSelectionHighlight? _selectionHighlight;

	// The engine's own values, which turning the look off puts back.
	private bool _classicHighlightCurrentLine;
	private bool _classicAllowScrollBelowDocument;

	private EngineBrush? _classicCurrentLineBackground;

	/// <param name="editor">The editor control the look applies to.</param>
	/// <param name="theme">The colors the look takes its softened variants of.</param>
	internal SampleEditorLook(TextEditor editor, SampleTheme theme)
	{
		_editor = editor;
		_textArea = editor.TextArea;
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
		EditorSurface.SetLineHeightRatio(_editor, LineHeightRatio);

		_gutter = EditorGutter.Apply(_editor);

		ApplyCurrentLine();
		ApplySelection();

		_classicAllowScrollBelowDocument = _editor.Options.AllowScrollBelowDocument;
		_editor.Options.AllowScrollBelowDocument = true;

		_scrollBars = new SampleScrollBars(_editor);
		_foldChevrons = new SampleFadingFoldMargins(_editor);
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
		_foldChevrons?.Dispose();
		_scrollBars?.Dispose();

		_selectionHighlight = null;
		_smoothScroll = null;
		_caret = null;
		_foldChevrons = null;
		_scrollBars = null;

		_editor.Options.AllowScrollBelowDocument = _classicAllowScrollBelowDocument;

		RevertSelection();
		RevertCurrentLine();
		_gutter?.Dispose();
		_gutter = null;

		EditorSurface.SetLineHeightRatio(_editor, 0.0);
	}

	private void ApplyColors()
	{
		ArgbColor foreground = _theme.Foreground;
		TextView textView = _textArea.TextView;

		// A faint veil over the line of the caret reads as a highlight on either theme, with no border to draw an edge round it.
		textView.CurrentLineBackground = (foreground with { A = _theme.IsDark ? (byte)0x12 : (byte)0x0D }).ToBrush();
		textView.Redraw();

		_scrollBars?.ApplyTheme(_theme);
		_foldChevrons?.ApplyTheme(_theme);
		_caret?.ApplyTheme(_theme);
		_selectionHighlight?.ApplyTheme(_theme);
	}

	private void ApplyCurrentLine()
	{
		_classicHighlightCurrentLine = _editor.Options.HighlightCurrentLine;
		_classicCurrentLineBackground = _textArea.TextView.CurrentLineBackground;

		_editor.Options.HighlightCurrentLine = true;
		_textArea.TextView.CurrentLineBorder = new Pen(Brushes.Transparent, 0.0);
	}

	private void RevertCurrentLine()
	{
		_editor.Options.HighlightCurrentLine = _classicHighlightCurrentLine;
		_textArea.TextView.CurrentLineBackground = _classicCurrentLineBackground;
	}

	private void ApplySelection()
	{
		// The engine's style outlines the selection and paints its text in the highlight-text color, which is white on a light selection.
		_textArea.SelectionBorder = null;
		_textArea.SelectionForeground = null;
		_textArea.SelectionCornerRadius = SelectionCornerRadius;
	}

	private void RevertSelection()
	{
		_textArea.ClearValue(TextArea.SelectionBorderProperty);
		_textArea.ClearValue(TextArea.SelectionForegroundProperty);
		_textArea.ClearValue(TextArea.SelectionCornerRadiusProperty);
	}
}
