using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.InlayHints;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using LogicalDirection = System.Windows.Documents.LogicalDirection;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.InlayHints;

#endif // AVALONIA

/// <summary>
/// Draws the inlay hints of a document between its characters, without changing the text the document holds.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A hint takes horizontal space in front of the character at its offset and owns no offset of its own, so the caret,
/// the selection and the text of the document never see it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The caret crosses a hint in the key press that moves it over the next character, and a click on the hint puts
/// the caret at the offset the hint stands before.
/// </description>
/// </item>
/// <item>
/// <description>
/// The generator anchors each hint to the document it was set for, so an edit moves the hint with the text
/// until the next answer replaces the hints.
/// </description>
/// </item>
/// <item>
/// <description>The host removes the generator from the text view before the view is torn down.</description>
/// </item>
/// <item>
/// <description>
/// The generator is single-threaded: call its members from the thread that owns the view.
/// The controller of <see cref="InlayHintControllerFactory"/> sets the hints.
/// </description>
/// </item>
/// <item>
/// <description>
/// The text of a hint is italic and takes the color
/// of the key <see cref="LanguageFeaturesResourceKeys.InlayHintGeneratorForeground"/>, which the text view resolves,
/// so a switch of the theme variant redraws the hints. A <see cref="Style"/> that the host assigns outranks the key.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class InlayHintGenerator : VisualLineElementGenerator, IVisualLineTransformer
{
	private static readonly Brush s_fallbackForeground = new ArgbColor(A: 0xFF, R: 0x80, G: 0x80, B: 0x80).ToBrush();

	private readonly TextView _textView;
	private readonly ThemedTextRunStyle _themedStyle;

	// The style that the host assigned, which outranks the style of the key.
	private TextRunStyle? _style;

	// The document the segments are anchored to; a null document anchors nothing.
	private TextDocument? _document;
	private TextSegmentCollection<HintSegment>? _segments;

	/// <param name="textView">The text view that is redrawn when the hints change.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textView"/> is <see langword="null"/>.</exception>
	public InlayHintGenerator(TextView textView)
	{
		ArgumentNullException.ThrowIfNull(textView);

		_textView = textView;

		_themedStyle = new ThemedTextRunStyle(
			owner: textView,
			foregroundKey: LanguageFeaturesResourceKeys.InlayHintGeneratorForeground,
			fallbackForeground: s_fallbackForeground,
			isItalic: true
		);

		_themedStyle.Changed += (_, _) => _textView.Redraw();
	}

	/// <summary>
	/// How a hint is drawn, or <see langword="null"/> for the italic text of the key of the generator.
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

	/// <summary>The style the hints are drawn with now.</summary>
	internal TextRunStyle EffectiveStyle => _style ?? _themedStyle.Value;

	/// <summary>The hints on show, each at the offset its anchor holds now.</summary>
	/// <remarks>
	/// A hint that an edit deleted the text of is still listed, at the offset the anchor collapsed to.
	/// </remarks>
	public IReadOnlyList<(int Offset, InlayHint Hint)> Hints =>
		_segments is null ? [] : [.. _segments.OrderBy(segment => segment.StartOffset).Select(segment => (segment.StartOffset, segment.Hint))];

	/// <summary>Replaces the hints inside a range and redraws the view.</summary>
	/// <param name="range">
	/// The range the answer covers; the hints outside it stay, and the new hints address the text the view shows.
	/// </param>
	/// <param name="hints">The hints of the range; an empty list removes the hints inside the range.</param>
	/// <exception cref="ArgumentNullException"><paramref name="hints"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text view.</exception>
	/// <remarks>
	/// A hint outside <paramref name="range"/> or outside the text of the view is left out. A replaced document drops
	/// every earlier hint, because the anchors belong to the document they were made for.
	/// </remarks>
	public void SetHints(TextRange range, IReadOnlyList<InlayHint> hints)
	{
		ArgumentNullException.ThrowIfNull(hints);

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

		TextSegmentCollection<HintSegment> segments = _segments ??= new TextSegmentCollection<HintSegment>(document);

		foreach (
			HintSegment segment in segments.Where(segment => segment.StartOffset >= range.Offset && segment.StartOffset <= range.EndOffset).ToList()
		)
		{
			segments.Remove(segment);
		}

		foreach (InlayHint hint in hints)
		{
			if (hint.Offset >= range.Offset && hint.Offset <= range.EndOffset && hint.Offset <= document.TextLength)
				segments.Add(new HintSegment(hint) { StartOffset = hint.Offset, EndOffset = hint.Offset });
		}

		_textView.Redraw();
	}

	/// <inheritdoc/>
	public override int GetFirstInterestedOffset(int startOffset)
	{
		if (_segments is null || _segments.Count == 0 || !ReferenceEquals(CurrentContext.Document, _document))
			return -1;

		HintSegment? next = _segments.FindFirstSegmentWithStartAfter(startOffset);

		return next is not null && next.StartOffset <= CurrentContext.VisualLine.LastDocumentLine.EndOffset ? next.StartOffset : -1;
	}

	/// <inheritdoc/>
	public override VisualLineElement? ConstructElement(int offset)
	{
		if (_segments is null)
			return null;

		var text = new System.Text.StringBuilder();

		// Hints at one offset share one element, in the order the provider listed them.
		foreach (HintSegment segment in _segments.FindSegmentsContaining(offset).Where(segment => segment.StartOffset == offset))
		{
			InlayHint hint = segment.Hint;

			if (hint.PaddingLeft)
				text.Append(' ');

			text.Append(hint.Label);

			if (hint.PaddingRight)
				text.Append(' ');
		}

		return text.Length == 0 ? null : new HintElement(text.ToString(), CurrentContext.VisualLine);
	}

	/// <inheritdoc/>
	public void Transform(ITextRunConstructionContext context, IList<VisualLineElement> elements)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(elements);

		// The common case of a document without hints must not pay a pass over the elements of each rendered line.
		if (_segments is null || _segments.Count == 0)
			return;

		foreach (VisualLineElement element in elements)
		{
			if (element is HintElement)
				TextRunStyleApplier.Apply(element, EffectiveStyle);
		}
	}

	/// <summary>The anchored offset of one hint, which the collection moves with the edits of its document.</summary>
	private sealed class HintSegment(InlayHint hint) : TextSegment
	{
		internal InlayHint Hint { get; } = hint;
	}

	/// <summary>The drawn label of the hints at one offset, which holds no caret stop of its own.</summary>
	private sealed class HintElement(string text, VisualLine visualLine) : FormattedTextElement(text, 0)
	{
		/// <inheritdoc/>
		public override int GetNextCaretPosition(int visualColumn, LogicalDirection direction, CaretPositioningMode mode)
		{
			// A caret on the near side of the hint leaves for the stop beyond it, as if the hint were not there, so it costs no key press.
			if (direction == LogicalDirection.Forward && visualColumn == VisualColumn)
				return visualLine.GetNextCaretPosition(visualColumn: VisualColumn + VisualLength, direction, mode, allowVirtualSpace: false);

			if (direction == LogicalDirection.Backward && visualColumn > VisualColumn)
				return visualLine.GetNextCaretPosition(VisualColumn, direction, mode, allowVirtualSpace: false);

			return -1;
		}
	}
}
