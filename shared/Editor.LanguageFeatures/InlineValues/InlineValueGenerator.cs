using System.Text;
using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.InlineValues;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using LogicalDirection = System.Windows.Documents.LogicalDirection;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.InlineValues;

#endif // AVALONIA

/// <summary>
/// Draws the inline values of a document at the end of the lines they describe, without changing the text
/// the document holds.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The values of one line share one run of text after the last character of the line, in the order
/// of the source they describe, and a line without a value draws nothing.
/// </description>
/// </item>
/// <item>
/// <description>
/// The run owns no offset of its own, so the caret, the selection and the text of the document never see it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The text view gives the end of a line one stop of its own, so a caret at the end of the text of a line with values
/// takes one more step, to the far side of the run, before it leaves the line. A step back never rests on the run.
/// </description>
/// </item>
/// <item>
/// <description>
/// The generator anchors each value to the source it describes, so an edit moves the value with the text until the next
/// answer replaces the values.
/// </description>
/// </item>
/// <item>
/// <description>The host removes the generator from the text view before the view is torn down.</description>
/// </item>
/// <item>
/// <description>
/// The generator is single-threaded: call its members from the thread that owns the view.
/// The controller of <see cref="InlineValueControllerFactory"/> sets the values.
/// </description>
/// </item>
/// <item>
/// <description>
/// The text of a value is italic and takes the color
/// of the key <see cref="LanguageFeaturesResourceKeys.InlineValueGeneratorForeground"/>, which the text view resolves,
/// so a switch of the theme variant redraws the values. A <see cref="Style"/> that the host assigns outranks the key.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class InlineValueGenerator : VisualLineElementGenerator, IVisualLineTransformer
{
	private const string LeadingGap = "    ";
	private const string Separator = ", ";

	private static readonly Brush s_fallbackForeground = new ArgbColor(A: 0xFF, R: 0x80, G: 0x80, B: 0x80).ToBrush();

	private readonly TextView _textView;
	private readonly ThemedTextRunStyle _themedStyle;

	// The style that the host assigned, which outranks the style of the key.
	private TextRunStyle? _style;

	// The document the segments are anchored to; a null document anchors nothing.
	private TextDocument? _document;
	private TextSegmentCollection<ValueSegment>? _segments;

	/// <param name="textView">The text view that is redrawn when the values change.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textView"/> is <see langword="null"/>.</exception>
	public InlineValueGenerator(TextView textView)
	{
		ArgumentNullException.ThrowIfNull(textView);

		_textView = textView;

		_themedStyle = new ThemedTextRunStyle(
			owner: textView,
			foregroundKey: LanguageFeaturesResourceKeys.InlineValueGeneratorForeground,
			fallbackForeground: s_fallbackForeground,
			isItalic: true
		);

		_themedStyle.Changed += (_, _) => _textView.Redraw();
	}

	/// <summary>
	/// How the values are drawn, or <see langword="null"/> for the italic text of the key of the generator.
	/// </summary>
	/// <remarks>
	/// A style assigned between passes applies to the next pass, so the view is redrawn when the style changes.
	/// </remarks>
	public TextRunStyle? Style
	{
		get => _style;
		set
		{
			_style = value;
			_textView.Redraw();
		}
	}

	/// <summary>The style the values are drawn with now.</summary>
	internal TextRunStyle EffectiveStyle => _style ?? _themedStyle.Value;

	/// <summary>The values on show, each with the range its anchor holds now.</summary>
	/// <remarks>
	/// A value that an edit deleted the source of is still listed, with the empty range the anchor collapsed to.
	/// </remarks>
	public IReadOnlyList<(TextRange Range, string Text)> Values =>
		_segments is null
			? []
			:
			[
				.. _segments
					.OrderBy(segment => segment.StartOffset)
					.Select(segment => (new TextRange(segment.StartOffset, segment.Length), segment.Text)),
			];

	/// <summary>Replaces the values that start inside a range and redraws the view.</summary>
	/// <param name="range">
	/// The range the answer covers; the values outside it stay, and the new values address the text the view shows.
	/// </param>
	/// <param name="values">The values of the range; an empty list removes the values inside the range.</param>
	/// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text view.</exception>
	/// <remarks>
	/// A value that starts outside <paramref name="range"/> or ends outside the text of the view
	/// is left out. A replaced document drops every earlier value, because the anchors belong to the document
	/// they were made for.
	/// </remarks>
	public void SetValues(TextRange range, IReadOnlyList<ResolvedInlineValue> values)
	{
		ArgumentNullException.ThrowIfNull(values);

		_textView.Dispatcher.VerifyAccess();

		TextDocument? document = _textView.Document;

		if (!ReferenceEquals(document, _document))
		{
			_document = document;
			_segments = null;
		}

		if (document is null)
		{
			_textView.Redraw();
			return;
		}

		TextSegmentCollection<ValueSegment> segments = _segments ??= new TextSegmentCollection<ValueSegment>(document);

		foreach (
			ValueSegment segment in segments.Where(segment => segment.StartOffset >= range.Offset && segment.StartOffset <= range.EndOffset).ToList()
		)
		{
			segments.Remove(segment);
		}

		foreach (ResolvedInlineValue value in values)
		{
			bool isInRange = value.Range.Offset >= range.Offset && value.Range.Offset <= range.EndOffset;

			if (isInRange && value.Range.EndOffset <= document.TextLength && value.Text.Length > 0)
				segments.Add(new ValueSegment(value.Text) { StartOffset = value.Range.Offset, EndOffset = value.Range.EndOffset });
		}

		_textView.Redraw();
	}

	/// <inheritdoc/>
	public override int GetFirstInterestedOffset(int startOffset)
	{
		if (_segments is null || _segments.Count == 0 || !ReferenceEquals(CurrentContext.Document, _document))
			return -1;

		VisualLine line = CurrentContext.VisualLine;
		int lineEnd = line.LastDocumentLine.EndOffset;

		// The run stands at the end of the visual line, so a line draws it once, and only when a value starts on one of its document lines.
		ValueSegment? first = _segments.FindFirstSegmentWithStartAfter(line.FirstDocumentLine.Offset);

		return first is not null && first.StartOffset <= lineEnd && startOffset <= lineEnd ? lineEnd : -1;
	}

	/// <inheritdoc/>
	public override VisualLineElement? ConstructElement(int offset)
	{
		if (_segments is null)
			return null;

		VisualLine line = CurrentContext.VisualLine;
		int lineEnd = line.LastDocumentLine.EndOffset;

		if (offset != lineEnd)
			return null;

		var text = new StringBuilder(LeadingGap);
		bool isFirst = true;

		for (
			ValueSegment? segment = _segments.FindFirstSegmentWithStartAfter(line.FirstDocumentLine.Offset);
			segment is not null && segment.StartOffset <= lineEnd;
			segment = _segments.GetNextSegment(segment)
		)
		{
			if (!isFirst)
				text.Append(Separator);

			// A value is drawn on one line, so a line break inside its text would break the line it describes.
			text.Append(segment.Text.ReplaceLineEndings(" "));
			isFirst = false;
		}

		return isFirst ? null : new ValueElement(text.ToString(), line);
	}

	/// <inheritdoc/>
	public void Transform(ITextRunConstructionContext context, IList<VisualLineElement> elements)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(elements);

		// The common case of a document without values must not pay a pass over the elements of each rendered line.
		if (_segments is null || _segments.Count == 0)
			return;

		foreach (VisualLineElement element in elements)
		{
			if (element is ValueElement)
				TextRunStyleApplier.Apply(element, EffectiveStyle);
		}
	}

	/// <summary>The anchored range of one value, which the collection moves with the edits of its document.</summary>
	private sealed class ValueSegment(string text) : TextSegment
	{
		internal string Text { get; } = text;
	}

	/// <summary>The drawn text of the values of one line, which holds no caret stop of its own.</summary>
	private sealed class ValueElement(string text, VisualLine visualLine) : FormattedTextElement(text, 0)
	{
		/// <inheritdoc/>
		public override int GetNextCaretPosition(int visualColumn, LogicalDirection direction, CaretPositioningMode mode)
		{
			// A caret on the near side of the run leaves for the stop beyond it, as if the run were not there, so it costs no key press.
			if (direction == LogicalDirection.Forward && visualColumn == VisualColumn)
				return visualLine.GetNextCaretPosition(visualColumn: VisualColumn + VisualLength, direction, mode, allowVirtualSpace: false);

			if (direction == LogicalDirection.Backward && visualColumn > VisualColumn)
				return visualLine.GetNextCaretPosition(VisualColumn, direction, mode, allowVirtualSpace: false);

			return -1;
		}
	}
}
