#if AVALONIA
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

// The scenarios that pin where a squiggle is allowed to paint: inside the rows that hold the characters of its range, whatever the width,
// the line breaks, the wrapping and the line height around it. Each one measures the geometry that the renderer strokes, with the pen that
// strokes it, so a miter tip or an end cap that leaves the wave counts as paint.
public abstract partial class DiagnosticsRendererTestsBase
{
	private const double Tolerance = 1e-6;

	/// <summary>
	/// Makes each line of the editor taller than its font needs, the way a host with a roomier look does.
	/// </summary>
	/// <param name="editor">The editor to configure before it is shown.</param>
	/// <param name="factor">The multiple of the natural line height of the font; greater than one.</param>
	protected abstract void ApplyLineHeightFactor(TextEditor editor, double factor);

	[TestMethod]
	public void Draw_SquiggleOfAnyWidth_StrokeStaysInsideTheLineOfTheRange()
	{
		var editor = new TextEditor { Document = new TextDocument(new string('x', 80)), FontSize = 13.0 };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		Assert.IsNotEmpty(textView.VisualLines);

		(double top, double bottom) = RowOf(textView, offset: 0);

		// Every width from a single character up to several waves, so each remainder of the last partial wave is measured.
		for (int length = 1; length <= 40; length++)
		{
			Rect stroked = StrokedBoundsOf(textView, new DiagnosticSegment(new TextRange(10, length), DiagnosticSeverity.Error));

			Assert.IsGreaterThanOrEqualTo(top - Tolerance, stroked.Top, $"Length {length}: the stroke rises above the line.");
			Assert.IsLessThanOrEqualTo(bottom + Tolerance, stroked.Bottom, $"Length {length}: the stroke falls below the line.");
		}
	}

	[TestMethod]
	public void Draw_SquiggleOfAnyWidth_StrokeEndsWithinAStrokeOfTheRange()
	{
		var editor = new TextEditor { Document = new TextDocument(new string('x', 80)), FontSize = 13.0 };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		for (int length = 1; length <= 40; length++)
		{
			var segment = new DiagnosticSegment(new TextRange(10, length), DiagnosticSeverity.Error);
			var renderer = new DiagnosticsRenderer(textView);

			renderer.ApplySegments([segment]);

			Rect stroked = StrokedBoundsOf(renderer, textView);
			Rect plain = GeometryBoundsOf(renderer, textView);

			Assert.IsLessThanOrEqualTo(plain.Right + renderer.ErrorPen.Thickness, stroked.Right, $"Length {length}: the stroke runs past the range.");

			Assert.IsGreaterThanOrEqualTo(
				plain.Left - renderer.ErrorPen.Thickness,
				stroked.Left,
				$"Length {length}: the stroke starts before the range."
			);
		}
	}

	[TestMethod]
	[DataRow("\r\n")]
	[DataRow("\n")]
	public void Draw_RangeThatEndsInsideTheNextLine_PaintsBothLines(string lineBreak)
	{
		string text = $"alpha{lineBreak}beta{lineBreak}gamma";

		var editor = new TextEditor { Document = new TextDocument(text), FontSize = 13.0 };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		int secondLine = 5 + lineBreak.Length;

		Rect stroked = StrokedBoundsOf(textView, new DiagnosticSegment(new TextRange(3, secondLine + 2 - 3), DiagnosticSeverity.Error));

		(double firstTop, _) = RowOf(textView, offset: 0);
		(_, double secondBottom) = RowOf(textView, secondLine);

		Assert.IsGreaterThanOrEqualTo(firstTop - Tolerance, stroked.Top);
		Assert.IsLessThanOrEqualTo(secondBottom + Tolerance, stroked.Bottom);

		(double secondTop, _) = RowOf(textView, secondLine);

		Assert.IsGreaterThan(secondTop, stroked.Bottom, "The range covers characters of the second line, so its squiggle reaches that line.");
	}

	[TestMethod]
	public void Draw_RangeEndingAtTheDocumentEnd_WithoutATrailingLineBreak_StaysOnTheLastLine()
	{
		string text = "alpha\r\nbeta";

		var editor = new TextEditor { Document = new TextDocument(text), FontSize = 13.0 };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		Rect stroked = StrokedBoundsOf(textView, new DiagnosticSegment(TextRange.FromBounds(7, text.Length), DiagnosticSeverity.Error));

		(double top, double bottom) = RowOf(textView, offset: 7);

		Assert.IsGreaterThanOrEqualTo(top - Tolerance, stroked.Top);
		Assert.IsLessThanOrEqualTo(bottom + Tolerance, stroked.Bottom);
	}

	[TestMethod]
	public void Draw_RangeAcrossWrappedRows_PaintsEachRowWithinItsOwnBox()
	{
		var editor = new TextEditor
		{
			Document = new TextDocument(string.Join(' ', Enumerable.Repeat("word", 80))),
			FontSize = 13.0,
			WordWrap = true,
			Width = 240.0,
		};

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		int secondRow = FindRowStart(textView, rowIndex: 1);
		int thirdRow = FindRowStart(textView, rowIndex: 2);

		Rect stroked = StrokedBoundsOf(textView, new DiagnosticSegment(TextRange.FromBounds(secondRow - 3, thirdRow + 3), DiagnosticSeverity.Error));

		(double top, _) = RowOf(textView, secondRow - 3);
		(_, double bottom) = RowOf(textView, thirdRow + 3);

		Assert.IsGreaterThanOrEqualTo(top - Tolerance, stroked.Top);
		Assert.IsLessThanOrEqualTo(bottom + Tolerance, stroked.Bottom);
	}

	[TestMethod]
	[DataRow(1.35)]
	[DataRow(2.0)]
	public void Draw_LineHeightAboveOne_StrokeStaysInsideTheLineOfTheRange(double lineHeightFactor)
	{
		var editor = new TextEditor { Document = new TextDocument("alpha\r\nbeta gamma delta\r\nepsilon"), FontSize = 13.0 };

		ApplyLineHeightFactor(editor, lineHeightFactor);

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		(double top, double bottom) = RowOf(textView, offset: 7);

		for (int length = 1; length <= 14; length++)
		{
			Rect stroked = StrokedBoundsOf(textView, new DiagnosticSegment(new TextRange(7, length), DiagnosticSeverity.Error));

			Assert.IsGreaterThanOrEqualTo(top - Tolerance, stroked.Top, $"Length {length}: the stroke rises above the line.");
			Assert.IsLessThanOrEqualTo(bottom + Tolerance, stroked.Bottom, $"Length {length}: the stroke falls below the line.");
		}
	}

	private Rect StrokedBoundsOf(TextView textView, DiagnosticSegment segment) =>
		StrokedBoundsOrNullOf(textView, segment) ?? throw new AssertFailedException("The renderer drew nothing.");

	private Rect? StrokedBoundsOrNullOf(TextView textView, DiagnosticSegment segment)
	{
		var renderer = new DiagnosticsRenderer(textView);

		renderer.ApplySegments([segment]);

		return StrokedBoundsOrNullOf(renderer, textView);
	}

	private Rect StrokedBoundsOf(DiagnosticsRenderer renderer, TextView textView) =>
		StrokedBoundsOrNullOf(renderer, textView) ?? throw new AssertFailedException("The renderer drew nothing.");

	private Rect? StrokedBoundsOrNullOf(DiagnosticsRenderer renderer, TextView textView)
	{
		DrawingGroup? drawing = Render(renderer, textView);

		if (drawing is null)
			return null;

		Rect? union = null;

		foreach (Drawing child in drawing.Children)
		{
			var geometryDrawing = (GeometryDrawing)child;

			Assert.IsNotNull(geometryDrawing.Geometry);
			Assert.IsNotNull(geometryDrawing.Pen);

			union = Merge(union, geometryDrawing.Geometry.GetRenderBounds(geometryDrawing.Pen));
		}

		return union;
	}

	private Rect GeometryBoundsOf(DiagnosticsRenderer renderer, TextView textView)
	{
		DrawingGroup? drawing = Render(renderer, textView);

		Assert.IsNotNull(drawing);

		Rect? union = null;

		foreach (Drawing child in drawing.Children)
		{
			var geometryDrawing = (GeometryDrawing)child;

			Assert.IsNotNull(geometryDrawing.Geometry);

			union = Merge(union, geometryDrawing.Geometry.Bounds);
		}

		return union ?? throw new AssertFailedException("The renderer drew no geometry.");
	}

	private static Rect Merge(Rect? first, Rect second)
	{
		if (first is not Rect existing)
			return second;

		return new Rect(
			new Point(Math.Min(existing.Left, second.Left), Math.Min(existing.Top, second.Top)),
			new Point(Math.Max(existing.Right, second.Right), Math.Max(existing.Bottom, second.Bottom))
		);
	}

	// The top and bottom of the row that holds the character at the offset, in the coordinates of the text view; a line break belongs to the
	// row at the end of its line.
	private static (double Top, double Bottom) RowOf(TextView textView, int offset)
	{
		TextDocument document = textView.Document!;
		DocumentLine line = document.GetLineByOffset(offset);

		var position = new TextViewPosition(line.LineNumber, Math.Min(offset, line.EndOffset) - line.Offset + 1);
		double scroll = textView.ScrollOffset.Y;

		return (
			textView.GetVisualPosition(position, VisualYPosition.LineTop).Y - scroll,
			textView.GetVisualPosition(position, VisualYPosition.LineBottom).Y - scroll
		);
	}

	// The offset of the first character of a wrapped row of the first line, found as the first offset whose row differs from the one before.
	private static int FindRowStart(TextView textView, int rowIndex)
	{
		TextDocument document = textView.Document!;

		int row = 0;
		double previousTop = RowOf(textView, offset: 0).Top;

		for (int offset = 1; offset < document.GetLineByNumber(1).EndOffset; offset++)
		{
			double top = RowOf(textView, offset).Top;

			if (top > previousTop + 0.5)
			{
				row++;

				if (row == rowIndex)
					return offset;

				previousTop = top;
			}
		}

		return -1;
	}
}
