using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentLinks;

#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Rendering;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentLinks;

#endif // AVALONIA

/// <summary>
/// Underlines the links of a document while the editor renders the text view, and finds the link at an offset.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The colorizer anchors each link to the document it was set for, so an edit moves the underline with the text
/// until the next answer replaces the links.
/// </description>
/// </item>
/// <item><description>A link whose text an edit deleted draws nothing and is found nowhere.</description></item>
/// <item><description>A link that spans lines is underlined on each of them.</description></item>
/// <item>
/// <description>
/// A link takes the color of the key <see cref="LanguageFeaturesResourceKeys.DocumentLinkColorizerForeground"/>,
/// which the text view resolves, so a switch of the theme variant redraws the links.
/// A <see cref="Style"/> that the host assigns outranks the key.
/// </description>
/// </item>
/// <item>
/// <description>
/// The host removes the colorizer from the text view's line transformers before the view is torn down.
/// </description>
/// </item>
/// <item>
/// <description>
/// The colorizer is single-threaded: call its members from the thread that owns the view.
/// The controller of <see cref="DocumentLinkControllerFactory"/> sets the links.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class DocumentLinkColorizer : DocumentColorizingTransformer
{
	private static readonly Brush s_fallbackForeground = new ArgbColor(A: 0xFF, R: 0x00, G: 0x66, B: 0xCC).ToBrush();

	private readonly TextView _textView;
	private readonly ThemedTextRunStyle _themedStyle;
	private readonly Action<VisualLineElement> _apply;

	// The style that the host assigned, which outranks the style of the key.
	private TextRunStyle? _style;

	// The links as the provider answered them, whose ranges address the text of the answer.

	// The document the segments are anchored to; a null document anchors nothing.
	private TextDocument? _document;
	private TextSegmentCollection<LinkSegment>? _segments;

	/// <param name="textView">The text view that is redrawn when the links change.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textView"/> is <see langword="null"/>.</exception>
	public DocumentLinkColorizer(TextView textView)
	{
		ArgumentNullException.ThrowIfNull(textView);

		_textView = textView;

		_themedStyle = new ThemedTextRunStyle(
			owner: textView,
			foregroundKey: LanguageFeaturesResourceKeys.DocumentLinkColorizerForeground,
			fallbackForeground: s_fallbackForeground,
			isItalic: false,
			decorations: TextDecorations.Underline
		);

		_themedStyle.Changed += (_, _) => _textView.Redraw();
		_apply = element => TextRunStyleApplier.Apply(element, EffectiveStyle);
	}

	/// <summary>
	/// How a link is drawn, or <see langword="null"/> for the underlined text of the key of the colorizer.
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

	/// <summary>The style the links are drawn with now.</summary>
	internal TextRunStyle EffectiveStyle => _style ?? _themedStyle.Value;

	/// <summary>The links on show, as the provider answered them.</summary>
	/// <remarks>
	/// Their ranges address the text of the answer, so an edit makes them stale;
	/// <see cref="FindAt"/> reads the anchored position instead.
	/// </remarks>
	public IReadOnlyList<DocumentLink> Links { get; private set; } = [];

	/// <summary>Replaces the links the colorizer underlines and redraws the view.</summary>
	/// <param name="links">
	/// The links, whose ranges address the text the view shows; an empty list draws nothing.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="links"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text view.</exception>
	/// <remarks>
	/// A link that does not fit the text of the view is left out of the anchored ones but stays in <see cref="Links"/>.
	/// </remarks>
	public void SetLinks(IReadOnlyList<DocumentLink> links)
	{
		ArgumentNullException.ThrowIfNull(links);

		_textView.Dispatcher.VerifyAccess();

		TextDocument? document = _textView.Document;

		Links = links;

		_segments = null;
		_document = document;

		if (document is not null && links.Count > 0)
		{
			var segments = new TextSegmentCollection<LinkSegment>(document);

			foreach (DocumentLink link in links)
			{
				if (link.Range.FitsWithin(document.TextLength))
					segments.Add(new LinkSegment(link) { StartOffset = link.Range.Offset, EndOffset = link.Range.EndOffset });
			}

			_segments = segments;
		}

		_textView.Redraw();
	}

	/// <summary>Finds the link whose text holds an offset.</summary>
	/// <param name="offset">The zero-based offset in the text the view shows now.</param>
	/// <returns>
	/// The link, or <see langword="null"/> when none holds the offset. An offset at the end of a link finds that link
	/// unless another one starts there.
	/// </returns>
	public DocumentLink? FindAt(int offset)
	{
		if (_segments is null)
			return null;

		DocumentLink? endingHere = null;

		foreach (LinkSegment segment in _segments.FindSegmentsContaining(offset))
		{
			if (segment.Length == 0)
				continue;

			if (offset < segment.EndOffset)
				return segment.Link;

			endingHere ??= segment.Link;
		}

		return endingHere;
	}

	/// <inheritdoc/>
	protected override void ColorizeLine(DocumentLine line)
	{
		// The common case of a document without links must not pay a lookup per rendered line.
		if (_segments is null || _segments.Count == 0 || !ReferenceEquals(CurrentContext.Document, _document))
			return;

		foreach (LinkSegment segment in _segments.FindOverlappingSegments(line.Offset, line.Length))
		{
			// A link that spans lines is drawn on each of them, clipped to the line.
			int startOffset = Math.Max(segment.StartOffset, line.Offset);
			int endOffset = Math.Min(segment.EndOffset, line.EndOffset);

			if (endOffset > startOffset)
				ChangeLinePart(startOffset, endOffset, _apply);
		}
	}

	/// <summary>
	/// The anchored span of one link, whose offsets the collection moves with the edits of its document.
	/// </summary>
	private sealed class LinkSegment(DocumentLink link) : TextSegment
	{
		internal DocumentLink Link { get; } = link;
	}
}
