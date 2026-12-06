using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentHighlights;

#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentHighlights;

#endif // AVALONIA

/// <summary>
/// Draws the occurrences of the symbol at the caret as background rectangles behind the text of a text view.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// An occurrence is filled with the brush of its <see cref="DocumentHighlightKind"/>: <see cref="ReadBrush"/>,
/// <see cref="WriteBrush"/> or <see cref="TextBrush"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// Each brush is a translucent fill from a key of <see cref="LanguageFeaturesResourceKeys"/>
/// that starts with <c>DocumentHighlightRenderer</c>, which the text view resolves, so a theme-variant switch redraws
/// the occurrences.
/// </description>
/// </item>
/// <item>
/// <description>
/// A brush that the host assigns outranks its key, and the assignment redraws the layer.
/// </description>
/// </item>
/// <item>
/// <description>
/// The ranges address the text that the occurrences
/// were found for, so a host replaces them with <see cref="SetHighlights"/> whenever the text changes.
/// The controller of <see cref="DocumentHighlightControllerFactory"/> does.
/// </description>
/// </item>
/// <item>
/// <description>
/// The renderer draws in <see cref="KnownLayer.Background"/>, behind the selection and the text,
/// and it is single-threaded: call its members from the thread that owns the view.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class DocumentHighlightRenderer : IBackgroundRenderer
{
	private static readonly Brush s_fallbackTextBrush = new ArgbColor(A: 0x38, R: 0x80, G: 0x80, B: 0x80).ToBrush();
	private static readonly Brush s_fallbackReadBrush = new ArgbColor(A: 0x48, R: 0x58, G: 0xAA, B: 0xFF).ToBrush();
	private static readonly Brush s_fallbackWriteBrush = new ArgbColor(A: 0x58, R: 0xE2, G: 0xA5, B: 0x2C).ToBrush();

	private readonly TextView _textView;
	private readonly TextSegment _segment = new();

	private readonly ThemeResourceSource<Brush> _textSource;
	private readonly ThemeResourceSource<Brush> _readSource;
	private readonly ThemeResourceSource<Brush> _writeSource;

	// The brushes that the host assigned, which outrank the brushes of the keys.
	private Brush? _textBrush;
	private Brush? _readBrush;
	private Brush? _writeBrush;

	/// <param name="textView">The text view whose layer the renderer redraws when the occurrences change.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textView"/> is <see langword="null"/>.</exception>
	public DocumentHighlightRenderer(TextView textView)
	{
		ArgumentNullException.ThrowIfNull(textView);

		_textView = textView;

		_textSource = new ThemeResourceSource<Brush>(textView, LanguageFeaturesResourceKeys.DocumentHighlightRendererTextBrush, s_fallbackTextBrush);
		_readSource = new ThemeResourceSource<Brush>(textView, LanguageFeaturesResourceKeys.DocumentHighlightRendererReadBrush, s_fallbackReadBrush);

		_writeSource = new ThemeResourceSource<Brush>(
			textView,
			LanguageFeaturesResourceKeys.DocumentHighlightRendererWriteBrush,
			s_fallbackWriteBrush
		);

		_textSource.Changed += (_, _) => _textView.InvalidateLayer(Layer);
		_readSource.Changed += (_, _) => _textView.InvalidateLayer(Layer);
		_writeSource.Changed += (_, _) => _textView.InvalidateLayer(Layer);
	}

	/// <summary>The brush that fills an occurrence that is plain text, or whose use is not known.</summary>
	/// <remarks>
	/// The getter returns the brush the host assigned,
	/// or the brush of <see cref="LanguageFeaturesResourceKeys.DocumentHighlightRendererTextBrush"/>.
	/// Assigning <see langword="null"/> returns to the key.
	/// </remarks>
	[AllowNull]
	public Brush TextBrush
	{
		get => _textBrush ?? _textSource.Value;
		set
		{
			_textBrush = value;
			_textView.InvalidateLayer(Layer);
		}
	}

	/// <summary>The brush that fills an occurrence that reads the symbol.</summary>
	/// <remarks>
	/// The getter returns the brush the host assigned,
	/// or the brush of <see cref="LanguageFeaturesResourceKeys.DocumentHighlightRendererReadBrush"/>.
	/// Assigning <see langword="null"/> returns to the key.
	/// </remarks>
	[AllowNull]
	public Brush ReadBrush
	{
		get => _readBrush ?? _readSource.Value;
		set
		{
			_readBrush = value;
			_textView.InvalidateLayer(Layer);
		}
	}

	/// <summary>The brush that fills an occurrence that writes the symbol.</summary>
	/// <remarks>
	/// The getter returns the brush the host assigned,
	/// or the brush of <see cref="LanguageFeaturesResourceKeys.DocumentHighlightRendererWriteBrush"/>.
	/// Assigning <see langword="null"/> returns to the key.
	/// </remarks>
	[AllowNull]
	public Brush WriteBrush
	{
		get => _writeBrush ?? _writeSource.Value;
		set
		{
			_writeBrush = value;
			_textView.InvalidateLayer(Layer);
		}
	}

	/// <summary>The occurrences the renderer draws now.</summary>
	public IReadOnlyList<DocumentHighlight> Highlights { get; private set; } = [];

	/// <inheritdoc/>
	public KnownLayer Layer => KnownLayer.Background;

	/// <summary>Replaces the occurrences the renderer draws and redraws the layer.</summary>
	/// <param name="highlights">
	/// The occurrences, whose ranges address the text the view shows; an empty list draws nothing.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="highlights"/> is <see langword="null"/>.</exception>
	public void SetHighlights(IReadOnlyList<DocumentHighlight> highlights)
	{
		ArgumentNullException.ThrowIfNull(highlights);

		Highlights = highlights;
		_textView.InvalidateLayer(Layer);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textView"/> or <paramref name="drawingContext"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// An occurrence that does not fit the text of the view is skipped, and a pass over a view that has not completed
	/// a layout draws nothing.
	/// </remarks>
	public void Draw(TextView textView, DrawingContext drawingContext)
	{
		ArgumentNullException.ThrowIfNull(textView);
		ArgumentNullException.ThrowIfNull(drawingContext);

		if (Highlights.Count == 0 || !textView.VisualLinesValid || textView.Document is not { } document)
			return;

		foreach (DocumentHighlight highlight in Highlights)
		{
			if (highlight.Range.IsEmpty || !highlight.Range.FitsWithin(document.TextLength))
				continue;

			_segment.StartOffset = highlight.Range.Offset;
			_segment.Length = highlight.Range.Length;

			Brush brush = highlight.Kind switch
			{
				DocumentHighlightKind.Read => ReadBrush,
				DocumentHighlightKind.Write => WriteBrush,
				_ => TextBrush,
			};

			foreach (Rect rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, _segment, false))
				drawingContext.DrawRectangle(brush, null, rect);
		}
	}
}
