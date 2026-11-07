using System.Collections.ObjectModel;
using Nickelony.CodeKit.Editor.Indentation;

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
/// A whitespace-only line takes its guides from the nearest content lines, by the rule of <see cref="IndentationOperations.CountBlankLineGuides"/>.
/// </para>
/// <para>
/// The search covers a bounded number of lines, so a line in a long run of blank lines can draw no guides.
/// </para>
/// <para>
/// The renderer starts with a sample pen so it is visible without configuration. Assign <see cref="Pen"/> for the host's theme.
/// </para>
/// <para>
/// Assign a pen whose color fits the theme, because the sample color is fixed.
/// </para>
/// <para>
/// A new pen does not redraw by itself, so invalidate the view afterwards, for example with <c>TextView.Redraw()</c>.
/// </para>
/// <para>
/// An <c>EditorVisualPalette</c> assigns the pen of a theme in one call.
/// </para>
/// </remarks>
public sealed class IndentationGuideRenderer : IBackgroundRenderer
{
	/// <summary>The number of document lines that a whitespace-only line searches in each direction for a content line.</summary>
	/// <remarks>
	/// The bound keeps the work of one draw pass small, so a long run of blank lines can leave its middle lines without guides.
	/// </remarks>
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

		int indentationSize = Math.Clamp(textView.Options.IndentationSize, 1, IndentationOperations.MaxSize);
		Vector scrollOffset = textView.ScrollOffset;
		Size pixelSize = PixelSnapHelpers.GetPixelSize(textView);
		Pen pen = _pen;

		foreach (VisualLine visualLine in visualLines)
		{
			int guideCount = GetGuideCount(document, visualLine.FirstDocumentLine, indentationSize);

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

	private static int GetGuideCount(TextDocument document, DocumentLine line, int indentationSize)
	{
		if (TryCountIndentationColumns(document, line, indentationSize, out int columns))
			return IndentationOperations.CountGuides(columns, indentationSize);

		int? above = FindNeighborColumns(document, line, direction: -1, indentationSize);
		int? below = FindNeighborColumns(document, line, direction: 1, indentationSize);

		return IndentationOperations.CountBlankLineGuides(above, below, indentationSize);
	}

	private static int? FindNeighborColumns(TextDocument document, DocumentLine line, int direction, int indentationSize)
	{
		int lineNumber = line.LineNumber;

		for (int scanned = 0; scanned < MaxNeighborScanLines; scanned++)
		{
			lineNumber += direction;

			if (lineNumber < 1 || lineNumber > document.LineCount)
				return null;

			DocumentLine neighbor = document.GetLineByNumber(lineNumber);

			if (TryCountIndentationColumns(document, line: neighbor, indentationSize, out int columns))
				return columns;
		}

		return null;
	}

	/// <summary>Counts the columns of the leading whitespace of a line, and says whether the line holds text after it.</summary>
	/// <param name="document">The document that holds the line.</param>
	/// <param name="line">The line whose leading whitespace is counted.</param>
	/// <param name="indentationSize">The number of columns between two tab stops.</param>
	/// <param name="columns">The indentation columns the leading whitespace reaches.</param>
	/// <returns><see langword="true"/> when the line holds text after the whitespace; otherwise, <see langword="false"/>.</returns>
	private static bool TryCountIndentationColumns(TextDocument document, DocumentLine line, int indentationSize, out int columns)
	{
		columns = 0;

		for (int offset = line.Offset; offset < line.EndOffset; offset++)
		{
			char character = document.GetCharAt(offset);

			if (character is not (' ' or '\t'))
				return true;

			columns = IndentationOperations.AdvanceColumn(columns, character, indentationSize);
		}

		return false;
	}
}
