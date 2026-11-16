using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentColors;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using LogicalDirection = System.Windows.Documents.LogicalDirection;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentColors;

#endif // AVALONIA

/// <summary>
/// Draws a small swatch of its color in front of each piece of text that stands for a color, without changing the text.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A swatch takes horizontal space in front of the first character of its color and has no offset, so the caret,
/// the selection and the text never see it.
/// </description>
/// </item>
/// <item>
/// <description>The caret crosses a swatch in the key press that moves it over the next character.</description>
/// </item>
/// <item>
/// <description>A click on a swatch raises <see cref="ColorActivated"/> when the button is released.</description>
/// </item>
/// <item>
/// <description>
/// The generator anchors each color to the document it was set for, so an edit moves the swatch with the text
/// until the next answer replaces the colors.
/// </description>
/// </item>
/// <item>
/// <description>The host removes the generator from the text view before the view is torn down.</description>
/// </item>
/// <item>
/// <description>The generator is single-threaded, so call its members from the thread that owns the view.</description>
/// </item>
/// <item>
/// <description>The controller of <see cref="DocumentColorControllerFactory"/> sets the colors.</description>
/// </item>
/// <item>
/// <description>
/// The border of a swatch
/// is the brush of the key <see cref="LanguageFeaturesResourceKeys.DocumentColorGeneratorSwatchBorderBrush"/>,
/// which the text view resolves, so a switch of the theme variant redraws the swatches.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class DocumentColorGenerator : VisualLineElementGenerator
{
	private static readonly Brush s_fallbackSwatchBorderBrush = new ArgbColor(A: 0xFF, R: 0x80, G: 0x80, B: 0x80).ToBrush();

	private readonly TextView _textView;
	private readonly ThemeResourceSource<Brush> _swatchBorderSource;

	// The document the segments are anchored to; a null document anchors nothing.
	private TextDocument? _document;
	private TextSegmentCollection<ColorSegment>? _segments;

	/// <param name="textView">The text view that is redrawn when the colors change.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textView"/> is <see langword="null"/>.</exception>
	public DocumentColorGenerator(TextView textView)
	{
		ArgumentNullException.ThrowIfNull(textView);

		_textView = textView;

		_swatchBorderSource = new ThemeResourceSource<Brush>(
			textView,
			LanguageFeaturesResourceKeys.DocumentColorGeneratorSwatchBorderBrush,
			s_fallbackSwatchBorderBrush
		);

		_swatchBorderSource.Changed += (_, _) => _textView.Redraw();
	}

	/// <summary>Raised on the thread of the view when the user clicks a swatch.</summary>
	public event EventHandler<ColorActivatedEventArgs>? ColorActivated;

	/// <summary>The colors on show, as the provider answered them.</summary>
	public IReadOnlyList<DocumentColor> Colors { get; private set; } = [];

	/// <summary>Replaces the colors the generator draws and redraws the view.</summary>
	/// <param name="colors">
	/// The colors, whose ranges address the text the view shows; an empty list draws nothing.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="colors"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text view.</exception>
	/// <remarks>
	/// A color that does not fit the text of the view is left out of the anchored ones but stays
	/// in <see cref="Colors"/>.
	/// </remarks>
	public void SetColors(IReadOnlyList<DocumentColor> colors)
	{
		ArgumentNullException.ThrowIfNull(colors);

		_textView.Dispatcher.VerifyAccess();

		TextDocument? document = _textView.Document;

		Colors = colors;

		_segments = null;
		_document = document;

		if (document is not null && colors.Count > 0)
		{
			var segments = new TextSegmentCollection<ColorSegment>(document);

			foreach (DocumentColor color in colors)
			{
				if (color.Range.FitsWithin(document.TextLength))
					segments.Add(new ColorSegment(color) { StartOffset = color.Range.Offset, EndOffset = color.Range.EndOffset });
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

		ColorSegment? next = _segments.FindFirstSegmentWithStartAfter(startOffset);

		return next is not null && next.StartOffset <= CurrentContext.VisualLine.LastDocumentLine.EndOffset ? next.StartOffset : -1;
	}

	/// <inheritdoc/>
	public override VisualLineElement? ConstructElement(int offset)
	{
		if (_segments is null)
			return null;

		ColorSegment? segment = _segments.FindSegmentsContaining(offset).FirstOrDefault(candidate => candidate.StartOffset == offset);

		return segment is null ? null : new SwatchElement(CreateSwatch(segment.Color), CurrentContext.VisualLine);
	}

	// The swatch is as tall as the text rises above its baseline and stands on the baseline, so it reads as a square beside the first character.
	private Border CreateSwatch(DocumentColor color)
	{
		double size = Math.Max(4.0, _textView.DefaultBaseline - 1.0);

		var swatch = new Border
		{
			Width = size,
			Height = size,
			Background = color.Color.ToArgb().ToBrush(),
			BorderBrush = _swatchBorderSource.Value,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(2.0),
			Margin = new Thickness(left: 0.0, top: 0.0, right: 4.0, bottom: 0.0),
		};

		TextBlock.SetBaselineOffset(swatch, size);

		// The press belongs to the swatch, so the editor starts no selection, and the release raises the event: the host opens its list after the button is
		// up, so the focus that the click gives back to the editor cannot dismiss it.
		bool isPressed = false;

#if AVALONIA
		swatch.Cursor = new Cursor(StandardCursorType.Hand);

		swatch.PointerPressed += (_, e) =>
		{
			isPressed = e.GetCurrentPoint(null).Properties.IsLeftButtonPressed;
			e.Handled = isPressed;
		};

		swatch.PointerReleased += (_, e) =>
		{
			if (!isPressed)
				return;

			isPressed = false;
			e.Handled = true;
			ColorActivated?.Invoke(this, new ColorActivatedEventArgs(color));
		};
#else
		swatch.Cursor = Cursors.Hand;

		swatch.MouseLeftButtonDown += (_, e) =>
		{
			isPressed = true;
			e.Handled = true;
		};

		swatch.MouseLeftButtonUp += (_, e) =>
		{
			if (!isPressed)
				return;

			isPressed = false;
			e.Handled = true;
			ColorActivated?.Invoke(this, new ColorActivatedEventArgs(color));
		};
#endif // AVALONIA

		return swatch;
	}

	/// <summary>The anchored range of one color, which the collection moves with the edits of its document.</summary>
	private sealed class ColorSegment(DocumentColor color) : TextSegment
	{
		internal DocumentColor Color { get; } = color;
	}

	/// <summary>The swatch of one color, which holds no caret stop of its own.</summary>
	private sealed class SwatchElement(Border swatch, VisualLine visualLine) : InlineObjectElement(0, swatch)
	{
		/// <inheritdoc/>
		public override int GetNextCaretPosition(int visualColumn, LogicalDirection direction, CaretPositioningMode mode)
		{
			// A caret on the near side of the swatch leaves for the stop beyond it, as if the swatch were not there, so it costs no key press.
			if (direction == LogicalDirection.Forward && visualColumn == VisualColumn)
				return visualLine.GetNextCaretPosition(visualColumn: VisualColumn + VisualLength, direction, mode, allowVirtualSpace: false);

			if (direction == LogicalDirection.Backward && visualColumn > VisualColumn)
				return visualLine.GetNextCaretPosition(VisualColumn, direction, mode, allowVirtualSpace: false);

			return -1;
		}
	}
}
