#if AVALONIAEDIT
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif

// The scenarios that pin which rows a range paints: a range that ends at the first column of a row paints nothing on that row, whether the
// row follows a line break or a wrap, and a position keeps the mark it has on its own row.
public abstract partial class DiagnosticsRendererTestsBase
{
	[TestMethod]
	[DataRow("\r\n")]
	[DataRow("\n")]
	public void Draw_RangeEndingAtTheStartOfTheNextLine_PaintsNothingOnThatLine(string lineBreak)
	{
		string text = $"alpha{lineBreak}beta{lineBreak}gamma";

		var editor = new TextEditor { Document = new TextDocument(text), FontSize = 13.0 };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		// The range covers "alpha" and its line break, so it ends at the first column of the second line.
		Rect stroked = StrokedBoundsOf(textView, new DiagnosticSegment(new TextRange(0, 5 + lineBreak.Length), DiagnosticSeverity.Error));

		(double top, double bottom) = RowOf(textView, offset: 0);

		Assert.IsGreaterThanOrEqualTo(top - Tolerance, stroked.Top);
		Assert.IsLessThanOrEqualTo(bottom + Tolerance, stroked.Bottom, "The squiggle reaches the line that the range ends at the start of.");
	}

	[TestMethod]
	[DataRow("\r\n")]
	[DataRow("\n")]
	public void Draw_PositionAtTheEndOfALine_StaysOnThatLine(string lineBreak)
	{
		string text = $"alpha{lineBreak}beta{lineBreak}gamma";

		var editor = new TextEditor { Document = new TextDocument(text), FontSize = 13.0 };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		// An empty range at the end of the first line marks the position before its line break.
		Rect stroked = StrokedBoundsOf(textView, new DiagnosticSegment(new TextRange(5, 0), DiagnosticSeverity.Error));

		(double top, double bottom) = RowOf(textView, offset: 0);

		Assert.IsGreaterThanOrEqualTo(top - Tolerance, stroked.Top);
		Assert.IsLessThanOrEqualTo(bottom + Tolerance, stroked.Bottom, "The mark of a position at a line end spills onto the next line.");
	}

	[TestMethod]
	[DataRow("\r\n")]
	[DataRow("\n")]
	public void Draw_RangeOverAnEmptyLinesBreak_StaysOnThatLine(string lineBreak)
	{
		string text = $"alpha{lineBreak}{lineBreak}gamma";

		var editor = new TextEditor { Document = new TextDocument(text), FontSize = 13.0 };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		int emptyLine = 5 + lineBreak.Length;

		Rect stroked = StrokedBoundsOf(textView, new DiagnosticSegment(new TextRange(emptyLine, lineBreak.Length), DiagnosticSeverity.Error));

		(double top, double bottom) = RowOf(textView, emptyLine);

		Assert.IsGreaterThanOrEqualTo(top - Tolerance, stroked.Top);
		Assert.IsLessThanOrEqualTo(bottom + Tolerance, stroked.Bottom, "The squiggle of an empty line reaches the line below it.");
	}

	[TestMethod]
	[DataRow("\r\n")]
	[DataRow("\n")]
	public void Draw_RangeEndingAtTheDocumentEnd_AfterATrailingLineBreak_PaintsNothingOnTheEmptyLastLine(string lineBreak)
	{
		string text = $"alpha{lineBreak}beta{lineBreak}";

		var editor = new TextEditor { Document = new TextDocument(text), FontSize = 13.0 };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		int beta = 5 + lineBreak.Length;

		// The range covers "beta" and the final line break, so it ends at the first column of the empty last line.
		Rect stroked = StrokedBoundsOf(textView, new DiagnosticSegment(TextRange.FromBounds(beta, text.Length), DiagnosticSeverity.Error));

		(double top, double bottom) = RowOf(textView, beta);

		Assert.IsGreaterThanOrEqualTo(top - Tolerance, stroked.Top);
		Assert.IsLessThanOrEqualTo(bottom + Tolerance, stroked.Bottom, "The squiggle reaches the empty line after the last line break.");
	}

	[TestMethod]
	[DataRow("\r\n")]
	[DataRow("\n")]
	public void Draw_PositionAtTheDocumentEnd_AfterATrailingLineBreak_StillDrawsAMark(string lineBreak)
	{
		string text = $"alpha{lineBreak}beta{lineBreak}";

		var editor = new TextEditor { Document = new TextDocument(text), FontSize = 13.0 };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		Rect? stroked = StrokedBoundsOrNullOf(textView, new DiagnosticSegment(new TextRange(text.Length, 0), DiagnosticSeverity.Error));

		Assert.IsNotNull(stroked, "A position at the end of the document stays visible.");
		Assert.IsGreaterThan(0.0, stroked.Value.Width);
	}

	[TestMethod]
	public void Draw_RangeEndingAtTheStartOfAWrappedRow_PaintsNothingOnThatRow()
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

		Assert.IsGreaterThan(0, secondRow, "The premise: the text wraps.");
		Assert.IsGreaterThan(secondRow, thirdRow, "The premise: the text wraps onto a third row.");

		// The range covers the first two rows and ends at the first column of the third.
		Rect stroked = StrokedBoundsOf(textView, new DiagnosticSegment(TextRange.FromBounds(0, thirdRow), DiagnosticSeverity.Error));

		(double top, _) = RowOf(textView, offset: 0);
		(_, double secondBottom) = RowOf(textView, secondRow);

		Assert.IsGreaterThanOrEqualTo(top - Tolerance, stroked.Top);
		Assert.IsLessThanOrEqualTo(secondBottom + Tolerance, stroked.Bottom, "The squiggle reaches the wrapped row that the range ends at the start of.");
	}

	[TestMethod]
	public void Draw_AttachedToARealView_PaintsNoPixelOfAWideRangeBelowItsLine()
	{
		var editor = new TextEditor { Document = new TextDocument("alpha beta gamma\r\ndelta"), FontSize = 13.0 };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		DiagnosticsRenderer renderer = CreateRenderer(textView, new DiagnosticSegment(TextRange.FromBounds(6, 18), DiagnosticSeverity.Error));

		renderer.ErrorPen = CreateFrozenPen(Colors.Magenta);

		textView.BackgroundRenderers.Add(renderer);

		var bitmap = TestBitmapRendering.PumpAndRender(textView);

		Assert.IsTrue(TestBitmapRendering.TryGetColorRowBounds(bitmap, stripWidth: int.MaxValue, target: Colors.Magenta, minRow: out _, out int maxRow));

		(_, double bottom) = RowOf(textView, offset: 0);

		Assert.IsLessThan(Math.Ceiling(bottom), (double)maxRow, "A painted pixel lies below the line of the range.");
	}
}
