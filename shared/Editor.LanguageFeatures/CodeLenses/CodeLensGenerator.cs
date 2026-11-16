using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeLenses;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using LogicalDirection = System.Windows.Documents.LogicalDirection;
using TextElement = System.Windows.Documents.TextElement;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeLenses;

#endif // AVALONIA

/// <summary>
/// Draws the code lenses of a document as a line of text above the line of their declaration,
/// without changing the text.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A line that holds lenses grows by a row, which shows the lenses of the line side by side above the first character
/// that is not whitespace.
/// </description>
/// </item>
/// <item>
/// <description>
/// The lens text is smaller than the editor's, by <see cref="CodeLensPresentationOptions.FontScale"/>,
/// and centered in a row as tall as that text needs.
/// </description>
/// </item>
/// <item>
/// <description>
/// The row belongs to the visual line, so a line number keeps standing next to the text of its line, and no line
/// is added to the document.
/// </description>
/// </item>
/// <item>
/// <description>
/// The row paints the background of the editor behind its lenses, so a highlight of the line, such as its selection,
/// stops at the text. It hides what the layers behind it draw in that band too, such as an indent guide.
/// </description>
/// </item>
/// <item><description>A click on a lens that carries a command raises <see cref="LensActivated"/>.</description></item>
/// <item>
/// <description>
/// The generator anchors each lens to the document it was set for, so an edit moves the lens with the text
/// until the next answer replaces the lenses.
/// </description>
/// </item>
/// <item>
/// <description>
/// The factory removes the generator from the text view when its controller is disposed.
/// The generator is single-threaded, so call its members from the thread that owns the view.
/// </description>
/// </item>
/// <item><description>The controller of <see cref="CodeLensControllerFactory"/> sets the lenses.</description></item>
/// <item>
/// <description>
/// The text of a lens takes the color
/// of the key <see cref="LanguageFeaturesResourceKeys.CodeLensControllerFactoryLensForeground"/>, which the text view
/// resolves and the row reads when it is built, so a switch of the theme variant redraws the rows.
/// </description>
/// </item>
/// <item><description>A <see cref="Style"/> that the host assigns outranks the key.</description></item>
/// </list>
/// </remarks>
internal sealed class CodeLensGenerator : VisualLineElementGenerator
{
	// The background of the row reaches this far to each side, past any view, because the row stands at the indentation of its line, moves with the
	// horizontal scroll, and the width of the view is not known when it is built.
	private const double RowBackgroundReach = 50_000.0;

	// The row is never shorter than this multiple of the lens font size, as in Visual Studio Code, so an editor whose line height is tight against its
	// font would not squeeze the lens row until its text touches the lines around it.
	private const double MinimumRowToFontSizeRatio = 1.3;

	private static readonly Brush s_fallbackForeground = new ArgbColor(A: 0xFF, R: 0x80, G: 0x80, B: 0x80).ToBrush();

	private readonly TextView _textView;
	private readonly ThemedTextRunStyle _themedStyle;

	// The style that the host assigned, which outranks the style of the key.
	private TextRunStyle? _style;

	private double _fontScale = CodeLensPresentationOptions.Default.FontScale;
	private string? _fontFamilySource;

	// The document the segments are anchored to; a null document anchors nothing.
	private TextDocument? _document;
	private TextSegmentCollection<LensSegment>? _segments;

	/// <param name="textView">The text view that is redrawn when the lenses change.</param>
	internal CodeLensGenerator(TextView textView)
	{
		_textView = textView;

		_themedStyle = new ThemedTextRunStyle(
			owner: textView,
			foregroundKey: LanguageFeaturesResourceKeys.CodeLensControllerFactoryLensForeground,
			fallbackForeground: s_fallbackForeground,
			isItalic: false
		);

		_themedStyle.Changed += (_, _) => _textView.Redraw();
	}

	/// <summary>Raised on the thread of the view when the user presses a lens that carries a command.</summary>
	internal event EventHandler<LensActivatedEventArgs>? LensActivated;

	/// <summary>How a lens is drawn, or <see langword="null"/> for the text of the key of the lens.</summary>
	/// <remarks>
	/// A style assigned between passes applies to the next pass, so the view is redrawn when the style changes.
	/// </remarks>
	internal TextRunStyle? Style
	{
		get => _style;
		set
		{
			_style = value;
			_textView.Redraw();
		}
	}

	/// <summary>The size of the lens text as a multiple of the editor's font size.</summary>
	internal double FontScale
	{
		get => _fontScale;
		set
		{
			_fontScale = value;
			_textView.Redraw();
		}
	}

	/// <summary>
	/// The source of the lens font family, or <see langword="null"/> or blank for the family of the editor.
	/// </summary>
	internal string? FontFamilySource
	{
		get => _fontFamilySource;
		set
		{
			_fontFamilySource = value;
			_textView.Redraw();
		}
	}

	/// <summary>The style the lenses are drawn with now.</summary>
	internal TextRunStyle EffectiveStyle => _style ?? _themedStyle.Value;

	/// <summary>The lenses on show, as the provider answered them.</summary>
	internal IReadOnlyList<CodeLens> Lenses { get; private set; } = [];

	/// <summary>Replaces the lenses the generator draws and redraws the view.</summary>
	/// <param name="lenses">
	/// The lenses, whose ranges address the text the view shows; an empty list draws nothing.
	/// </param>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text view.</exception>
	/// <remarks>
	/// A lens without text, and a lens that does not fit the text of the view, are left out of the anchored ones
	/// but stay in <see cref="Lenses"/>.
	/// </remarks>
	internal void SetLenses(IReadOnlyList<CodeLens> lenses)
	{
		_textView.Dispatcher.VerifyAccess();

		TextDocument? document = _textView.Document;

		Lenses = lenses;

		_segments = null;
		_document = document;

		if (document is not null && lenses.Count > 0)
		{
			var segments = new TextSegmentCollection<LensSegment>(document);

			foreach (CodeLens lens in lenses)
			{
				if (lens.Title is not null && lens.Range.FitsWithin(document.TextLength))
					segments.Add(new LensSegment(lens) { StartOffset = lens.Range.Offset, EndOffset = lens.Range.Offset });
			}

			_segments = segments;
		}

		_textView.Redraw();
	}

	/// <inheritdoc/>
	public override int GetFirstInterestedOffset(int startOffset)
	{
		if (_segments is null || _segments.Count == 0 || !ReferenceEquals(CurrentContext.Document, _document))
			return -1;

		// The row stands above the first character of the line that is not whitespace, so the question is asked once, with the offset of that character.
		DocumentLine line = CurrentContext.VisualLine.FirstDocumentLine;
		int anchor = TextUtilities.GetWhitespaceAfter(CurrentContext.Document, line.Offset).EndOffset;

		return startOffset <= anchor && LensesOf(line).Any() ? anchor : -1;
	}

	/// <inheritdoc/>
	public override VisualLineElement? ConstructElement(int offset)
	{
		DocumentLine line = CurrentContext.VisualLine.FirstDocumentLine;
		List<CodeLens> lenses = [.. LensesOf(line)];

		return lenses.Count == 0 ? null : new LensElement(CreateRow(lenses), CurrentContext.VisualLine);
	}

	private IEnumerable<CodeLens> LensesOf(DocumentLine line)
	{
		if (_segments is null)
			yield break;

		// Lenses of one line read in the order of their offsets, which is the order of the declarations they belong to.
		for (
			LensSegment? segment = _segments.FindFirstSegmentWithStartAfter(line.Offset);
			segment is not null && segment.StartOffset <= line.EndOffset;
			segment = _segments.GetNextSegment(segment)
		)
		{
			yield return segment.Lens;
		}
	}

	// The row is as tall as the scaled title, with MinimumRowToFontSizeRatio as the floor, and sits on the baseline of the text below, so the lenses
	// fill the band above it. The title is centered by its measured height, because Avalonia measures a text block shorter than the editor's line,
	// so a title at the top sits high.
	private Canvas CreateRow(IReadOnlyList<CodeLens> lenses)
	{
		double lineHeight = _textView.DefaultLineHeight;
		double lensFontSize = TextElement.GetFontSize(_textView) * _fontScale;

		TextRunStyle style = EffectiveStyle;

		var panel = new StackPanel { Orientation = Orientation.Horizontal };

		foreach (CodeLens lens in lenses)
		{
			var block = new TextBlock
			{
				Text = lens.Title,
				Foreground = style.Foreground,
				FontSize = lensFontSize,
				FontWeight = TextElement.GetFontWeight(_textView),
				FontStretch = TextElement.GetFontStretch(_textView),
				Margin = new Thickness(left: 0.0, top: 0.0, right: 16.0, bottom: 0.0),
			};

			block.FontFamily = string.IsNullOrWhiteSpace(_fontFamilySource)
				? TextElement.GetFontFamily(_textView)
				: new FontFamily(_fontFamilySource);

			if (style.IsItalic)
#if AVALONIA
				block.FontStyle = FontStyle.Italic;
#else
				block.FontStyle = FontStyles.Italic;
#endif

			if (lens.Command is not null)
			{
#if AVALONIA
				block.Cursor = new Cursor(StandardCursorType.Hand);
				block.PointerPressed += (_, e) => Activate(lens, e);
#else
				block.Cursor = Cursors.Hand;
				block.MouseLeftButtonDown += (_, e) => Activate(lens, e);
#endif
			}

			panel.Children.Add(block);
		}

		// The row is attached after it is built, so the title is measured here, with the font set on it above, to learn what it needs.
		panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

		double titleHeight = panel.DesiredSize.Height;
		double rowHeight = Math.Max(titleHeight, Math.Max(lineHeight * _fontScale, lensFontSize * MinimumRowToFontSizeRatio));

		// The gap that the engine adds to a line that holds an inline object is taken out, half of it above the row.
		double halfGap = LineGapOf(_textView) / 2.0;

		var row = new Canvas
		{
			Width = 0.0,
			Height = rowHeight + lineHeight - (halfGap * 2.0),
			UseLayoutRounding = false,
		};

		// The highlights of the line, such as its selection, are as tall as the whole visual line, so the lens row hides the part of them that
		// lies behind it under the background of the editor.
		if (_textView.GetService(typeof(TextEditor)) is TextEditor { Background: { } background })
		{
			var backdrop = new Border
			{
				Background = background,
				Width = RowBackgroundReach * 2.0,
				Height = rowHeight,
			};

			Canvas.SetLeft(backdrop, -RowBackgroundReach);
			Canvas.SetTop(backdrop, -halfGap);
			row.Children.Add(backdrop);
		}

		Canvas.SetTop(panel, -halfGap + ((rowHeight - titleHeight) / 2.0));
		row.Children.Add(panel);
		TextBlock.SetBaselineOffset(row, rowHeight + _textView.DefaultBaseline - halfGap);

		return row;
	}

#if AVALONIA
	// Avalonia adds the line gap of the font to a line that holds an inline object, half above and half below, and puts the baseline of its text
	// half a gap under the ascent, so a row that ignores the gap sits half a gap too low and its line is a gap too tall.
	private static double LineGapOf(TextView textView)
	{
		var glyphs = new Typeface(
			fontFamily: TextElement.GetFontFamily(textView),
			style: TextElement.GetFontStyle(textView),
			weight: TextElement.GetFontWeight(textView),
			stretch: TextElement.GetFontStretch(textView)
		).GlyphTypeface;

		return glyphs.Metrics.LineGap * TextElement.GetFontSize(textView) / glyphs.Metrics.DesignEmHeight;
	}
#else
	private static double LineGapOf(TextView textView) => 0.0;
#endif // AVALONIA

#if AVALONIA
	private void Activate(CodeLens lens, PointerPressedEventArgs e)
	{
		if (!e.GetCurrentPoint(null).Properties.IsLeftButtonPressed)
			return;

		e.Handled = true;
		LensActivated?.Invoke(this, new LensActivatedEventArgs(lens));
	}
#else
	private void Activate(CodeLens lens, MouseButtonEventArgs e)
	{
		e.Handled = true;
		LensActivated?.Invoke(this, new LensActivatedEventArgs(lens));
	}
#endif // AVALONIA

	/// <summary>The anchored offset of one lens, which the collection moves with the edits of its document.</summary>
	private sealed class LensSegment(CodeLens lens) : TextSegment
	{
		internal CodeLens Lens { get; } = lens;
	}

	/// <summary>The row of the lenses of one line, which holds no caret stop of its own.</summary>
	private sealed class LensElement(Canvas row, VisualLine visualLine) : InlineObjectElement(0, row)
	{
		/// <inheritdoc/>
		public override int GetNextCaretPosition(int visualColumn, LogicalDirection direction, CaretPositioningMode mode)
		{
			// A caret on the near side of the row leaves for the stop beyond it, as if the row were not there, so it costs no key press.
			if (direction == LogicalDirection.Forward && visualColumn == VisualColumn)
				return visualLine.GetNextCaretPosition(visualColumn: VisualColumn + VisualLength, direction, mode, allowVirtualSpace: false);

			if (direction == LogicalDirection.Backward && visualColumn > VisualColumn)
				return visualLine.GetNextCaretPosition(VisualColumn, direction, mode, allowVirtualSpace: false);

			return -1;
		}
	}
}
