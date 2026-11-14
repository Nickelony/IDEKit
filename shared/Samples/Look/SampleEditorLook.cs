using System.Collections.Specialized;
using Nickelony.CodeKit.Editor.Media;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
using EngineBrush = Avalonia.Media.IBrush;
using EngineElement = Avalonia.Controls.Control;
#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using EngineBrush = System.Windows.Media.Brush;
using EngineElement = System.Windows.UIElement;
#endif // AVALONIAEDIT

namespace Nickelony.Samples;

/// <summary>
/// Gives one editor the look of a modern code editor, over the properties and seams that AvalonEdit and AvaloniaEdit offer, and takes it off
/// again so that the engine's own look can be compared.
/// </summary>
/// <remarks>
/// Everything here is a property of the engine control, a margin, a text-view layer or a resource of the editor; nothing reaches into the
/// engine's internals. The look follows the theme the session applies.
/// </remarks>
internal sealed class SampleEditorLook : IDisposable
{
	/// <summary>The height of a line as a multiple of the font size, which Monaco and Visual Studio Code use on Windows.</summary>
	private const double LineHeightRatio = 1.35;

	private const double SelectionCornerRadius = 3.0;
	private const double GutterLeftPadding = 10.0;
	private const double GutterRightPadding = 6.0;
	private const double TextLeftPadding = 8.0;

	private readonly TextEditor _editor;
	private readonly TextArea _textArea;
	private readonly UiDispatcher _dispatcher;

	private SampleTheme _theme;
	private bool _isModern;

	private SampleLineNumberMargin? _lineNumbers;

	private EngineElement? _plainLineNumbers;
	private EngineElement? _dottedLine;

	private int _dottedLineIndex;
	private Border? _textPadding;
	private bool _isFixingMargins;

	private SampleScrollBars? _scrollBars;
	private SampleFadingFoldMargins? _foldChevrons;
	private SampleSmoothCaret? _caret;
	private SampleSmoothScroll? _smoothScroll;
	private SampleSelectionHighlight? _selectionHighlight;

	// The engine's own values, which turning the look off puts back.
	private bool _classicHighlightCurrentLine;
	private bool _classicAllowScrollBelowDocument;

	private EngineBrush? _classicCurrentLineBackground;

#if AVALONIAEDIT
	private double _classicLineHeightFactor;
#else
	private FontFamily? _classicFontFamily;
#endif

	/// <param name="editor">The editor control the look applies to.</param>
	/// <param name="theme">The colors the look takes its softened variants of.</param>
	internal SampleEditorLook(TextEditor editor, SampleTheme theme)
	{
		_editor = editor;
		_textArea = editor.TextArea;
		_dispatcher = UiDispatcher.From(editor.Dispatcher);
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
		ApplyLineHeight();
		ApplyGutter();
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
		RevertGutter();
		RevertLineHeight();
	}

	private void ApplyColors()
	{
		ArgbColor foreground = _theme.Foreground;
		TextView textView = _textArea.TextView;

		if (_lineNumbers is not null)
		{
			_lineNumbers.SetValue(TextBlock.ForegroundProperty, _theme.LineNumber.ToBrush());
			_lineNumbers.ActiveForeground = _theme.Foreground.ToBrush();
		}

		// A faint veil over the line of the caret reads as a highlight on either theme, with no border to draw an edge round it.
		textView.CurrentLineBackground = (foreground with { A = _theme.IsDark ? (byte)0x12 : (byte)0x0D }).ToBrush();
		textView.Redraw();

		_scrollBars?.ApplyTheme(_theme);
		_foldChevrons?.ApplyTheme(_theme);
		_caret?.ApplyTheme(_theme);
		_selectionHighlight?.ApplyTheme(_theme);
	}

	private void ApplyLineHeight()
	{
#if AVALONIAEDIT
		_classicLineHeightFactor = _editor.Options.LineHeightFactor;

		// The engine multiplies the height of a text line by this factor; the ratio to the font size is what a user sees. A font that is
		// already taller than the target keeps the engine's factor.
		double textHeight = _textArea.TextView.DefaultLineHeight / _classicLineHeightFactor;
		_editor.Options.LineHeightFactor = Math.Max(_classicLineHeightFactor, LineHeightRatio * _editor.FontSize / textHeight);
#else
		// The text formatter takes the line height from the family's line spacing, which is relative to the font size.
		_classicFontFamily = _editor.FontFamily;

		// Only a family that has no name of its own accepts a line spacing, so the named family becomes the target of a composite one.
		double spacing = Math.Max(LineHeightRatio, _classicFontFamily.LineSpacing);

		var family = new FontFamily { LineSpacing = spacing };
		family.FamilyMaps.Add(new FontFamilyMap { Target = _classicFontFamily.Source });

		// A composite family keeps the baseline of its font, which leaves the extra height below the text; half of it moves above.
		family.Baseline = _classicFontFamily.Baseline + ((spacing - _classicFontFamily.LineSpacing) / 2.0);

		_editor.FontFamily = family;
#endif // AVALONIAEDIT
	}

	private void RevertLineHeight()
	{
#if AVALONIAEDIT
		_editor.Options.LineHeightFactor = _classicLineHeightFactor;
#else
		if (_classicFontFamily is not null)
			_editor.FontFamily = _classicFontFamily;
#endif
	}

	private void ApplyGutter()
	{
		var margins = _textArea.LeftMargins;

		for (int index = 0; index < margins.Count; index++)
		{
			if (margins[index] is LineNumberMargin plain && _lineNumbers is null)
			{
				_plainLineNumbers = plain;
				_lineNumbers = new SampleLineNumberMargin(_textArea) { Margin = new Thickness(left: GutterLeftPadding, top: 0, right: GutterRightPadding, bottom: 0) };

				margins[index] = _lineNumbers;
			}
			else if (DottedLineMargin.IsDottedLineMargin(margins[index]) && _dottedLine is null)
			{
				_dottedLine = margins[index];
				_dottedLineIndex = index;
			}
		}

		if (_dottedLine is not null)
			margins.Remove(_dottedLine);

		_textPadding = new Border { Width = TextLeftPadding };
		margins.Add(_textPadding);

		margins.CollectionChanged += HandleMarginsChanged;
	}

	private void RevertGutter()
	{
		var margins = _textArea.LeftMargins;
		margins.CollectionChanged -= HandleMarginsChanged;

		if (_textPadding is not null)
			margins.Remove(_textPadding);

		if (_dottedLine is not null)
			margins.Insert(Math.Min(_dottedLineIndex, margins.Count), _dottedLine);

		if (_lineNumbers is not null && _plainLineNumbers is not null)
		{
			int index = margins.IndexOf(_lineNumbers);

			_lineNumbers.Detach();

			if (index >= 0)
				margins[index] = _plainLineNumbers;
		}

		_textPadding = null;
		_dottedLine = null;
		_lineNumbers = null;
		_plainLineNumbers = null;
	}

	// The folding margin joins the gutter after the padding when a language session starts later, so the padding moves back to the end.
	private void HandleMarginsChanged(object? sender, NotifyCollectionChangedEventArgs e)
	{
		if (_textPadding is null || _isFixingMargins || _textArea.LeftMargins.IndexOf(_textPadding) == _textArea.LeftMargins.Count - 1)
			return;

		_isFixingMargins = true;

		_dispatcher.Post(() =>
		{
			var margins = _textArea.LeftMargins;

			if (_textPadding is not null && margins.Remove(_textPadding))
				margins.Add(_textPadding);

			_isFixingMargins = false;
		});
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
