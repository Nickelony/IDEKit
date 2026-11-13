using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Navigation;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Identifiers;
using static Nickelony.CodeKit.Editor.Avalonia.Tests.DocumentTestHelpers;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.Editor.Wpf.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Identifiers;
using static Nickelony.CodeKit.Editor.Wpf.Tests.DocumentTestHelpers;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class TextAreaExtensionsTests
{
	[TestMethod]
	public void TryGetOffsetFromPoint_InsideVisualLine_MapsToThatLine()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		Assert.IsNotEmpty(textView.VisualLines);

		VisualLine secondLine = textView.VisualLines.First(line => line.FirstDocumentLine.LineNumber == 2);
		double lineTop = secondLine.GetTextLineVisualYPosition(secondLine.TextLines[0], VisualYPosition.TextTop);

		Point textAreaPoint = TestHost.TranslatePointTo(textView, new Point(2.0, lineTop + 2.0), editor.TextArea);

		bool resolved = editor.TextArea.TryGetOffsetFromPoint(textAreaPoint, out int offset);

		Assert.IsTrue(resolved);
		Assert.AreEqual(2, editor.Document.GetLineByOffset(offset).LineNumber);
	}

	[TestMethod]
	public void TryGetOffsetFromPoint_RightAfterARedraw_MapsToThatLine()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		Assert.IsNotEmpty(textView.VisualLines);

		VisualLine secondLine = textView.VisualLines.First(line => line.FirstDocumentLine.LineNumber == 2);
		double lineTop = secondLine.GetTextLineVisualYPosition(secondLine.TextLines[0], VisualYPosition.TextTop);

		Point textAreaPoint = TestHost.TranslatePointTo(textView, new Point(2.0, lineTop + 2.0), editor.TextArea);

		// A redraw, such as a semantic-token update, clears the visual lines until the next layout pass runs.
		textView.Redraw();

		Assert.IsFalse(textView.VisualLinesValid, "Premise: the redraw must leave the visual lines invalid.");

		bool resolved = editor.TextArea.TryGetOffsetFromPoint(textAreaPoint, out int offset);

		Assert.IsTrue(resolved);
		Assert.AreEqual(2, editor.Document.GetLineByOffset(offset).LineNumber);
	}

	[TestMethod]
	public void TryGetOffsetFromPoint_OutsideVisualLines_ReturnsFalse()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		Point textAreaPoint = TestHost.TranslatePointTo(editor.TextArea.TextView, new Point(2.0, 100000.0), editor.TextArea);

		bool resolved = editor.TextArea.TryGetOffsetFromPoint(textAreaPoint, out int offset);

		Assert.IsFalse(resolved);
		Assert.AreEqual(0, offset);
	}

	[TestMethod]
	public void TryGetOffsetFromPoint_PastLineEnd_ClampsToLineEnd()
	{
		TextEditor editor = TestHost.CreateEditor("abcdef");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		TextView textView = editor.TextArea.TextView;

		Assert.IsNotEmpty(textView.VisualLines);

		VisualLine line = textView.VisualLines[0];
		double lineTop = line.GetTextLineVisualYPosition(line.TextLines[0], VisualYPosition.TextTop);

		// The point is beyond the end of the text but still inside the rendered viewport, so the offset clamps to the line end.
		Point textAreaPoint = TestHost.TranslatePointTo(textView, new Point(500.0, lineTop + 2.0), editor.TextArea);

		bool resolved = editor.TextArea.TryGetOffsetFromPoint(textAreaPoint, out int offset);

		Assert.IsTrue(resolved);
		Assert.AreEqual(editor.Document.TextLength, offset);
	}

	[TestMethod]
	public void TryGetTextOffsetFromPoint_OverTheText_MapsToTheOffsetUnderThePoint()
	{
		TextEditor editor = TestHost.CreateEditor("first line\r\nsecond");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		// A pixel past the start of the second character, which the mapping rounds to the boundary before it on either engine.
		VisualLine firstLine = editor.TextArea.TextView.VisualLines[0];
		double x = firstLine.GetVisualPosition(1, VisualYPosition.TextTop).X + 1.0;

		Assert.IsTrue(editor.TextArea.TryGetTextOffsetFromPoint(PointOnFirstLine(editor, x), out int offset));
		Assert.AreEqual(1, offset);
	}

	[TestMethod]
	public void TryGetTextOffsetFromPoint_PastTheEndOfALine_ReturnsFalse()
	{
		TextEditor editor = TestHost.CreateEditor("first line\r\nsecond");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		// The clamped mapping reports the end of the line there, which would pick its last word from the blank space after it.
		Assert.IsFalse(editor.TextArea.TryGetTextOffsetFromPoint(PointOnFirstLine(editor, x: 400.0), out int offset));
		Assert.AreEqual(0, offset);
	}

	[TestMethod]
	public void TryGetTextOffsetFromPoint_OverALeftMargin_ReturnsFalse()
	{
		TextEditor editor = TestHost.CreateEditor("first line\r\nsecond");
		editor.ShowLineNumbers = true;
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		// The point lies over the line numbers, left of the text view, where the clamped mapping reports the start of the line and its first word.
		Assert.IsFalse(editor.TextArea.TryGetTextOffsetFromPoint(PointOnFirstLine(editor, x: -4.0), out int offset));
		Assert.AreEqual(0, offset);
	}

	[TestMethod]
	public void TryGetOffsetFromPoint_TextAreaWithoutDocument_ReturnsFalse()
	{
		TextEditor editor = TestHost.CreateEditor("abc");
		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		editor.TextArea.Document = null!;

		bool resolved = editor.TextArea.TryGetOffsetFromPoint(new Point(2.0, 2.0), out int offset);

		Assert.IsFalse(resolved);
		Assert.AreEqual(0, offset);
	}

	[TestMethod]
	public void TryGetOffsetFromPoint_UnhostedTextArea_ReturnsFalse()
	{
		// A text area that was never loaded has no rendered view to map against; the Try contract reports a failed mapping.
		TextEditor editor = TestHost.CreateEditor("abc");

		bool resolved = editor.TextArea.TryGetOffsetFromPoint(new Point(0.0, 0.0), out int offset);

		Assert.IsFalse(resolved);
		Assert.AreEqual(0, offset);
	}

	[TestMethod]
	public void TryGetOffsetFromPoint_NullTextArea_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => TextAreaExtensions.TryGetOffsetFromPoint(null!, new Point(0.0, 0.0), out _));

	// A point inside the first row of the first line, at a distance from the left edge of the text, in the text area's coordinates.
	private static Point PointOnFirstLine(TextEditor editor, double x)
	{
		TextView textView = editor.TextArea.TextView;
		VisualLine firstLine = textView.VisualLines[0];
		double top = firstLine.GetTextLineVisualYPosition(firstLine.TextLines[0], VisualYPosition.TextTop);

		return TestHost.TranslatePointTo(textView, new Point(x, top + 2.0), editor.TextArea);
	}
}
