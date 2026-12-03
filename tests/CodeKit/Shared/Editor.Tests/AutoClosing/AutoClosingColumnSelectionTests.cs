#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.AutoClosing;
using Nickelony.CodeKit.Editor.Avalonia.AutoClosing;
using static Nickelony.CodeKit.Editor.Avalonia.Tests.EditingTestHelpers;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.AutoClosing;
using Nickelony.CodeKit.Editor.Wpf.AutoClosing;
using static Nickelony.CodeKit.Editor.Wpf.Tests.EditingTestHelpers;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>Covers typing an opening bracket over a column selection: each part is wrapped on its own.</summary>
[STATestClass]
public sealed class AutoClosingColumnSelectionTests
{
	private readonly AutoClosingService _service = new();

	[TestMethod]
	public void HandleTextEntering_OverAColumnSelection_WrapsEachPartAndKeepsTheColumnsSelected()
	{
		TextEditor editor = CreateEditor("abcd\nefgh", new TextViewPosition(1, 2), new TextViewPosition(2, 4));

		AppliedAutoClosing result = _service.HandleTextEntering(editor, CreateTextArgs(editor, "("), AutoClosingOptions.Default);

		Assert.IsTrue(result.DidWrapSelection);
		Assert.AreEqual("a(bc)d\ne(fg)h", Lf(editor.Text));
		Assert.IsInstanceOfType<RectangleSelection>(editor.TextArea.Selection);

		Assert.AreSequenceEqual(["bc", "fg"], SelectedParts(editor));
	}

	[TestMethod]
	public void HandleTextEntering_OverAColumnSelectionTwice_NestsTheWrapsAroundTheSameColumns()
	{
		TextEditor editor = CreateEditor("abcd\nefgh", new TextViewPosition(1, 2), new TextViewPosition(2, 4));

		_ = _service.HandleTextEntering(editor, CreateTextArgs(editor, "("), AutoClosingOptions.Default);
		_ = _service.HandleTextEntering(editor, CreateTextArgs(editor, "["), AutoClosingOptions.Default);

		Assert.AreEqual("a([bc])d\ne([fg])h", Lf(editor.Text));
	}

	[TestMethod]
	public void HandleTextEntering_OverAColumnSelection_IsOneUndoStep()
	{
		TextEditor editor = CreateEditor("abcd\nefgh", new TextViewPosition(1, 2), new TextViewPosition(2, 4));

		_ = _service.HandleTextEntering(editor, CreateTextArgs(editor, "("), AutoClosingOptions.Default);

		editor.Document.UndoStack.Undo();

		Assert.AreEqual("abcd\nefgh", Lf(editor.Text));
	}

	[TestMethod]
	public void HandleTextEntering_OverAColumnSelectionWithAShortLine_WrapsOnlyThePartsThatHoldText()
	{
		TextEditor editor = CreateEditor("abcd\ne\nghij", new TextViewPosition(1, 2), new TextViewPosition(3, 4));

		AppliedAutoClosing result = _service.HandleTextEntering(editor, CreateTextArgs(editor, "["), AutoClosingOptions.Default);

		Assert.IsTrue(result.DidWrapSelection);
		Assert.AreEqual("a[bc]d\ne\ng[hi]j", Lf(editor.Text));
	}

	[TestMethod]
	public void HandleTextEntering_OverAWhitespaceOnlyColumnSelection_LeavesTheEditToTheEditor()
	{
		TextEditor editor = CreateEditor("a  d\ne  h", new TextViewPosition(1, 2), new TextViewPosition(2, 4));

		AppliedAutoClosing result = _service.HandleTextEntering(editor, CreateTextArgs(editor, "("), AutoClosingOptions.Default);

		Assert.IsFalse(result.DidWrapSelection);
		Assert.AreEqual("a  d\ne  h", Lf(editor.Text));
	}

	private static TextEditor CreateEditor(string text, TextViewPosition start, TextViewPosition end)
	{
		var editor = new TextEditor { Document = new TextDocument(text) };

		editor.TextArea.Selection = new RectangleSelection(editor.TextArea, start, end);

		return editor;
	}

	private static string[] SelectedParts(TextEditor editor) =>
		[.. editor.TextArea.Selection.Segments.Select(segment => editor.Document.GetText(segment.StartOffset, segment.Length))];

	private static string Lf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
