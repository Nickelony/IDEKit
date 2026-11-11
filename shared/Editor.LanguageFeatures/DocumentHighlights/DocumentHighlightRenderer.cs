using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Brush = Avalonia.Media.IBrush;
using SolidBrush = Avalonia.Media.Immutable.ImmutableSolidColorBrush;
#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using SolidBrush = System.Windows.Media.SolidColorBrush;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentHighlights;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentHighlights;

#endif

/// <summary>Draws the occurrences of the symbol at the caret as background rectangles behind the text of a text view.</summary>
/// <remarks>
/// <para>
/// An occurrence is filled with the brush of its <see cref="DocumentHighlightKind"/>: <see cref="ReadBrush"/>,
/// <see cref="WriteBrush"/> or <see cref="TextBrush"/>. Each brush starts as a translucent sample that reads on a light and on a dark background,
/// so the renderer is visible without configuration. Assign brushes that match the host's theme, and invalidate the view after a brush changes,
/// because a brush assigned between passes applies to the next pass.
/// </para>
/// <para>
/// The ranges
/// address the text that the occurrences were found for, so a host replaces them with <see cref="SetHighlights"/> whenever the text changes;
/// the controller of <see cref="DocumentHighlightControllerFactory"/> does. The renderer draws in <see cref="KnownLayer.Background"/>,
/// behind the selection and the text, and it is single-threaded: call its members from the thread that owns the view.
/// </para>
/// </remarks>
public sealed class DocumentHighlightRenderer : IBackgroundRenderer
{
	private static readonly Brush s_textBrush = CreateBrush(a: 56, r: 128, g: 128, b: 128);
	private static readonly Brush s_readBrush = CreateBrush(a: 72, r: 88, g: 170, b: 255);
	private static readonly Brush s_writeBrush = CreateBrush(a: 88, r: 226, g: 165, b: 44);

	private readonly TextView _textView;
	private readonly TextSegment _segment = new();

	private Brush _textBrush = s_textBrush;
	private Brush _readBrush = s_readBrush;
	private Brush _writeBrush = s_writeBrush;

	private IReadOnlyList<DocumentHighlight> _highlights = [];

	/// <param name="textView">The text view whose layer the renderer redraws when the occurrences change.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textView"/> is <see langword="null"/>.</exception>
	public DocumentHighlightRenderer(TextView textView)
	{
		ArgumentNullException.ThrowIfNull(textView);
		_textView = textView;
	}

	/// <summary>The brush that fills an occurrence that is plain text, or whose use is not known.</summary>
	/// <exception cref="ArgumentNullException">The assigned brush is <see langword="null"/>.</exception>
	public Brush TextBrush
	{
		get => _textBrush;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			_textBrush = value;
		}
	}

	/// <summary>The brush that fills an occurrence that reads the symbol.</summary>
	/// <exception cref="ArgumentNullException">The assigned brush is <see langword="null"/>.</exception>
	public Brush ReadBrush
	{
		get => _readBrush;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			_readBrush = value;
		}
	}

	/// <summary>The brush that fills an occurrence that writes the symbol.</summary>
	/// <exception cref="ArgumentNullException">The assigned brush is <see langword="null"/>.</exception>
	public Brush WriteBrush
	{
		get => _writeBrush;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			_writeBrush = value;
		}
	}

	/// <summary>The occurrences the renderer draws now.</summary>
	public IReadOnlyList<DocumentHighlight> Highlights => _highlights;

	/// <inheritdoc/>
	public KnownLayer Layer => KnownLayer.Background;

	/// <summary>Replaces the occurrences the renderer draws and redraws the layer.</summary>
	/// <param name="highlights">The occurrences, whose ranges address the text the view shows; an empty list draws nothing.</param>
	/// <exception cref="ArgumentNullException"><paramref name="highlights"/> is <see langword="null"/>.</exception>
	public void SetHighlights(IReadOnlyList<DocumentHighlight> highlights)
	{
		ArgumentNullException.ThrowIfNull(highlights);

		_highlights = highlights;
		_textView.InvalidateLayer(Layer);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textView"/> or <paramref name="drawingContext"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// An occurrence that does not fit the text of the view is skipped, and a pass over a view that has not completed a layout draws nothing.
	/// </remarks>
	public void Draw(TextView textView, DrawingContext drawingContext)
	{
		ArgumentNullException.ThrowIfNull(textView);
		ArgumentNullException.ThrowIfNull(drawingContext);

		if (_highlights.Count == 0 || !textView.VisualLinesValid || textView.Document is not { } document)
			return;

		foreach (DocumentHighlight highlight in _highlights)
		{
			if (highlight.Range.IsEmpty || !highlight.Range.FitsWithin(document.TextLength))
				continue;

			_segment.StartOffset = highlight.Range.Offset;
			_segment.Length = highlight.Range.Length;

			Brush brush = highlight.Kind switch
			{
				DocumentHighlightKind.Read => _readBrush,
				DocumentHighlightKind.Write => _writeBrush,
				_ => _textBrush,
			};

			foreach (Rect rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, _segment, false))
				drawingContext.DrawRectangle(brush, null, rect);
		}
	}

	private static SolidBrush CreateBrush(byte a, byte r, byte g, byte b)
	{
#if AVALONIAEDIT
		return new SolidBrush(Color.FromArgb(a, r, g, b));
#else
		var brush = new SolidBrush(Color.FromArgb(a, r, g, b));
		brush.Freeze();

		return brush;
#endif
	}
}
