using Nickelony.CodeKit.Editor.Editing;
#if AVALONIAEDIT
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

[STATestClass]
public sealed class CodeEditorEditingExtensionsLineTests
{
	[TestMethod]
	public void SelectLine_SelectsContentExcludingTerminator()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		DocumentLine line = editor.Document.GetLineByNumber(2);

		editor.GetCodeEditor().SelectLine(line.LineNumber);

		Assert.AreEqual(5, editor.SelectionStart);
		Assert.AreEqual(3, editor.SelectionLength);
	}

	[TestMethod]
	public void ReplaceLine_ReplacesContentAndPreservesTerminator()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		DocumentLine line = editor.Document.GetLineByNumber(2);

		editor.GetCodeEditor().ReplaceLine(line.LineNumber, "TWO");

		Assert.AreEqual("one\r\nTWO\r\nthree", editor.Text);
	}

	[TestMethod]
	public void ReplaceLine_SelectReplacementFalse_PlacesCaretAfterTheReplacement()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		DocumentLine line = editor.Document.GetLineByNumber(2);

		editor.GetCodeEditor().ReplaceLine(line.LineNumber, "TWO");

		Assert.AreEqual("one\r\nTWO\r\nthree", editor.Text);
		Assert.AreEqual(0, editor.SelectionLength);
		Assert.AreEqual(8, editor.CaretOffset);
	}

	[TestMethod]
	public void ReplaceLine_SelectReplacementTrue_KeepsReplacementSelected()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		DocumentLine line = editor.Document.GetLineByNumber(2);

		editor.GetCodeEditor().ReplaceLine(line.LineNumber, "TWO", selection: LineReplacementSelectionMode.Select);

		Assert.AreEqual("one\r\nTWO\r\nthree", editor.Text);
		Assert.AreEqual(5, editor.SelectionStart);
		Assert.AreEqual(3, editor.SelectionLength);
		Assert.AreEqual(8, editor.CaretOffset);
	}

	[TestMethod]
	public void ReplaceLine_MultiLineReplacement_PlacesCaretAfterReplacement()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		DocumentLine line = editor.Document.GetLineByNumber(2);

		editor.GetCodeEditor().ReplaceLine(line.LineNumber, "A\r\nB");

		Assert.AreEqual("one\r\nA\r\nB\r\nthree", editor.Text);
		Assert.AreEqual(0, editor.SelectionLength);
		Assert.AreEqual(9, editor.CaretOffset);
	}

	[TestMethod]
	public void ReplaceLine_MultiLineReplacement_SelectReplacementTrue_KeepsSelection()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		DocumentLine line = editor.Document.GetLineByNumber(2);

		editor.GetCodeEditor().ReplaceLine(line.LineNumber, "A\r\nB", selection: LineReplacementSelectionMode.Select);

		Assert.AreEqual("one\r\nA\r\nB\r\nthree", editor.Text);
		Assert.AreEqual(5, editor.SelectionStart);
		Assert.AreEqual(4, editor.SelectionLength);
	}

	[TestMethod]
	public void ReplaceContent_EditsOnlyTheChangedSpan_AndKeepsACaretAfterItOnItsText()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		editor.Document.UndoStack.ClearAll();
		int caret = editor.Text.IndexOf("three", StringComparison.Ordinal) + 2;
		editor.CaretOffset = caret;

		editor.GetCodeEditor().ReplaceContent("one\r\nsecond\r\nthree");

		Assert.AreEqual("one\r\nsecond\r\nthree", editor.Text);
		Assert.AreEqual(caret + "second".Length - "two".Length, editor.CaretOffset);

		editor.Document.UndoStack.Undo();
		Assert.AreEqual("one\r\ntwo\r\nthree", editor.Text);
	}

	[TestMethod]
	public void ReplaceContent_WithATargetThatHoldsOtherText_Throws()
	{
		TextEditor editor = TestHost.CreateEditor("one");
		var target = new FakeEditTarget(editor);
		editor.Document.Text = "two";

		Assert.ThrowsExactly<InvalidOperationException>(() => editor.GetCodeEditor().ReplaceContent("three", target));
	}

	[TestMethod]
	public void ReplaceLine_IdenticalText_LeavesUndoStackUntouched()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo");
		editor.Document.UndoStack.ClearAll();

		editor.GetCodeEditor().ReplaceLine(1, "one");

		Assert.AreEqual("one\r\ntwo", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
		Assert.AreEqual(3, editor.CaretOffset);
	}

	[TestMethod]
	public void ReplaceLine_IdenticalTextWithSelection_KeepsReplacementSelected()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo");
		editor.Document.UndoStack.ClearAll();

		editor.GetCodeEditor().ReplaceLine(1, "one", selection: LineReplacementSelectionMode.Select);

		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
		Assert.AreEqual(0, editor.SelectionStart);
		Assert.AreEqual(3, editor.SelectionLength);
	}

	[TestMethod]
	public void ReplaceContent_IdenticalContent_LeavesUndoStackUntouched()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo");

		editor.Document.UndoStack.ClearAll();
		editor.Select(0, 2);

		editor.GetCodeEditor().ReplaceContent("one\r\ntwo");

		Assert.AreEqual("one\r\ntwo", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
		Assert.AreEqual(0, editor.SelectionStart);
		Assert.AreEqual(2, editor.SelectionLength);
	}

	[TestMethod]
	public void ReplaceLine_WithFakeEditTarget_AppliesOperationAndPublishesEditorDocument()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");
		DocumentLine line = editor.Document.GetLineByNumber(2);

		var target = new FakeEditTarget(editor);

		editor.GetCodeEditor().ReplaceLine(line.LineNumber, "TWO", editTarget: target);

		Assert.HasCount(1, target.Operations);

		TextEditOperation operation = target.Operations[0];

		Assert.AreEqual(line.Offset, operation.Range.Offset);
		Assert.AreEqual(line.EndOffset, operation.Range.EndOffset);
		Assert.AreEqual("TWO", operation.NewText);

		// The contract-honoring target publishes the replacement to the editor document before
		// returning, so the post-edit caret is derived from the updated document.
		Assert.AreEqual("one\r\nTWO\r\nthree", target.Text);
		Assert.AreEqual("one\r\nTWO\r\nthree", editor.Text);
		Assert.AreEqual(line.Offset + "TWO".Length, editor.CaretOffset);
		Assert.AreEqual(0, editor.SelectionLength);
	}

	[TestMethod]
	public void ReplaceContent_WithFakeEditTarget_AppliesOperationAndPublishesEditorDocument()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo");
		int originalLength = editor.Document.TextLength;

		var target = new FakeEditTarget(editor);

		editor.GetCodeEditor().ReplaceContent("x", target);

		Assert.HasCount(1, target.Operations);

		TextEditOperation operation = target.Operations[0];

		Assert.AreEqual(0, operation.Range.Offset);
		Assert.AreEqual(originalLength, operation.Range.EndOffset);
		Assert.AreEqual("x", operation.NewText);

		Assert.AreEqual("x", target.Text);
		Assert.AreEqual("x", editor.Text);

		// The caret sat where the edit starts, so it keeps its offset.
		Assert.AreEqual(0, editor.CaretOffset);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	[DataRow(3)]
	public void SelectLine_LineOutsideTheDocument_Throws(int lineNumber)
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo");

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => editor.GetCodeEditor().SelectLine(lineNumber));

		Assert.AreEqual(0, editor.SelectionStart);
		Assert.AreEqual(0, editor.SelectionLength);
	}

	[TestMethod]
	public void SelectLine_LineNumberAfterAnEarlierEdit_SelectsTheLineNowThere()
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo\r\nthree");

		editor.Document.Insert(0, "X");
		editor.GetCodeEditor().SelectLine(2);

		Assert.AreEqual("two", editor.SelectedText);
		Assert.AreEqual(6, editor.SelectionStart);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	[DataRow(3)]
	public void ReplaceLine_LineOutsideTheDocument_ThrowsWithoutChangingTheDocument(int lineNumber)
	{
		TextEditor editor = TestHost.CreateEditor("one\r\ntwo");

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => editor.GetCodeEditor().ReplaceLine(lineNumber, "X"));

		Assert.AreEqual("one\r\ntwo", editor.Text);
	}
}
