using System.Collections.ObjectModel;

#if AVALONIAEDIT
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using AvaloniaEdit.Utils;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Brush = Avalonia.Media.IBrush;
using Pen = Avalonia.Media.IPen;
#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using ICSharpCode.AvalonEdit.Utils;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Indentation;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Indentation;

#endif

/// <summary>Renders a vertical guide at each indentation level of the visible lines in a text view.</summary>
/// <remarks>
/// <para>
/// A guide sits at every level that the leading whitespace of a line reaches, counted in the columns of the editor's indentation size, so a tab
/// advances to the next level. The guides end before the line's own text. A wrapped visual line keeps them on every row.
/// </para>
/// <para>
/// A whitespace-only line shows the guides of the block around it, from the nearest content lines
/// above and below. The renderer starts with a sample pen so it is visible without configuration. Assign <see cref="Pen"/> for the host's theme,
/// because the sample color is fixed, and invalidate the view afterwards, for example with <c>TextView.Redraw()</c>, because a new pen
/// does not redraw by itself. An <c>EditorVisualPalette</c> assigns the pen of a theme in one call.
/// </para>
/// </remarks>
public sealed class IndentationGuideRenderer : IBackgroundRenderer
{
	/// <summary>The number of document lines a whitespace-only line searches in each direction for a content line.</summary>
	internal const int MaxNeighborScanLines = 64;

	private static readonly Brush s_sampleBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0x70, r: 0x80, g: 0x80, b: 0x80));

	private Pen _pen = SamplePen;

	/// <summary>The sample pen the renderer starts with.</summary>
	/// <remarks>
	/// Assign <see cref="Pen"/> for the host's own theme.
	/// </remarks>
	public static Pen SamplePen { get; } = BrushAndPenFactory.CreatePen(s_sampleBrush, 1.0);

	/// <summary>The pen that draws the guides.</summary>
	/// <exception cref="ArgumentNullException">The assigned pen is <see langword="null"/>.</exception>
	/// <remarks>
	/// The default is a sample pen; hosts should assign a theme-appropriate pen. Changing the pen does not redraw the view by itself.
	/// </remarks>
	public Pen Pen
	{
		get => _pen;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			_pen = value;
		}
	}

	/// <summary>The layer the renderer draws in.</summary>
	/// <remarks>
	/// The guides draw in <see cref="KnownLayer.Background"/>, so the text and the selection cover them.
	/// </remarks>
	public KnownLayer Layer => KnownLayer.Background;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textView"/> or <paramref name="drawingContext"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A view that has not laid out its visual lines, or has no document, draws nothing.
	/// </remarks>
	public void Draw(TextView textView, DrawingContext drawingContext)
	{
		ArgumentNullException.ThrowIfNull(textView);
		ArgumentNullException.ThrowIfNull(drawingContext);

		if (!textView.VisualLinesValid || textView.Document is not { } document)
			return;

		ReadOnlyCollection<VisualLine> visualLines = textView.VisualLines;
		double columnWidth = textView.WideSpaceWidth;

		// A view that has not measured its font, or has no visible line, has no column to draw a guide against.
		if (visualLines.Count == 0 || !(columnWidth > 0.0))
			return;

		int indentationSize = Math.Max(1, textView.Options.IndentationSize);
		Vector scrollOffset = textView.ScrollOffset;
		Size pixelSize = PixelSnapHelpers.GetPixelSize(textView);
		Pen pen = _pen;

		foreach (VisualLine visualLine in visualLines)
		{
			int guideCount = CountGuides(document, visualLine.FirstDocumentLine, indentationSize);

			if (guideCount == 0)
				continue;

			double top = visualLine.VisualTop - scrollOffset.Y;
			double bottom = top + visualLine.Height;

			for (int level = 0; level < guideCount; level++)
			{
				double offset = (level * indentationSize * columnWidth) - scrollOffset.X;
				double x = PixelSnapHelpers.PixelAlign(offset, pixelSize.Width);

				drawingContext.DrawLine(pen, new Point(x, top), new Point(x, bottom));
			}
		}
	}

	private static int CountGuides(TextDocument document, DocumentLine line, int indentationSize)
	{
		if (TryCountIndentationColumns(document, line, indentationSize, out int columns))
			return DivideRoundUp(columns, indentationSize);

		// A whitespace-only line takes the levels that its nearest content lines share, as the editor treats a line inside a block.
		int above = FindNeighborColumns(document, line, direction: -1, indentationSize);
		int below = FindNeighborColumns(document, line, direction: 1, indentationSize);

		if (above < 0 || below < 0)
			return 0;

		if (above < below)
			return 1 + (above / indentationSize);

		if (above == below)
			return DivideRoundUp(below, indentationSize);

		return 1 + (below / indentationSize);
	}

	private static int FindNeighborColumns(TextDocument document, DocumentLine line, int direction, int indentationSize)
	{
		int lineNumber = line.LineNumber;

		for (int scanned = 0; scanned < MaxNeighborScanLines; scanned++)
		{
			lineNumber += direction;

			if (lineNumber < 1 || lineNumber > document.LineCount)
				return -1;

			DocumentLine neighbor = document.GetLineByNumber(lineNumber);

			if (TryCountIndentationColumns(document, line: neighbor, indentationSize, out int columns))
				return columns;
		}

		return -1;
	}

	/// <summary>Counts the columns of the leading whitespace of a line, and says whether the line holds text after it.</summary>
	/// <param name="document">The document that holds the line.</param>
	/// <param name="line">The line whose leading whitespace is counted.</param>
	/// <param name="indentationSize">The number of columns between two tab stops.</param>
	/// <param name="columns">The indentation columns the leading whitespace reaches.</param>
	/// <returns><see langword="true"/> when the line holds text after the whitespace; otherwise, <see langword="false"/>.</returns>
	private static bool TryCountIndentationColumns(
		TextDocument document,
		DocumentLine line,
		int indentationSize,
		out int columns
	)
	{
		columns = 0;

		for (int offset = line.Offset; offset < line.EndOffset; offset++)
		{
			char character = document.GetCharAt(offset);

			if (character == ' ')
			{
				columns++;
				continue;
			}

			if (character == '\t')
			{
				columns += indentationSize - (columns % indentationSize);
				continue;
			}

			return true;
		}

		return false;
	}

	private static int DivideRoundUp(int value, int divisor) => (value + divisor - 1) / divisor;
}
