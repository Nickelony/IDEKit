#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Folding;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Editor.LineEditing;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Folding;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Editor.LineEditing;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
public sealed class CodeEditorLineEditingExtensionsTests
{
	private static TextEditor CreateEditor(string text, int caret, int selectionLength = 0)
	{
		TextEditor editor = TestHost.CreateEditor(text);
		editor.Select(caret, selectionLength);
		editor.Document.UndoStack.ClearAll();

		return editor;
	}

	[TestMethod]
	public void ApplyLineEdit_DuplicateLinesDown_CopiesTheLineAndMovesTheCaretToTheCopy()
	{
		TextEditor editor = CreateEditor("a\nbc\nd", caret: 3);

		bool changed = editor.GetCodeEditor().ApplyLineEdit(LineEditKind.DuplicateLinesDown);

		Assert.IsTrue(changed);
		Assert.AreEqual("a\nbc\nbc\nd", editor.Text);
		Assert.AreEqual(6, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLineEdit_MoveLinesUp_SwapsTheLinesAndKeepsTheSelectionOnTheMovedBlock()
	{
		TextEditor editor = CreateEditor("a\nb\nc\nd", caret: 2, selectionLength: 3);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.MoveLinesUp);

		Assert.AreEqual("b\nc\na\nd", editor.Text);
		Assert.AreEqual(0, editor.SelectionStart);
		Assert.AreEqual(3, editor.SelectionLength);
	}

	[TestMethod]
	public void ApplyLineEdit_AMoveIsOneUndoStep()
	{
		TextEditor editor = CreateEditor("a\nb\nc", caret: 2);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.MoveLinesDown);
		editor.Document.UndoStack.Undo();

		Assert.AreEqual("a\nb\nc", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ApplyLineEdit_MoveLinesUpOnTheFirstLine_LeavesTheDocumentAndTheUndoStackUntouched()
	{
		TextEditor editor = CreateEditor("a\nb", caret: 0);

		bool changed = editor.GetCodeEditor().ApplyLineEdit(LineEditKind.MoveLinesUp);

		Assert.IsFalse(changed);
		Assert.AreEqual("a\nb", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ApplyLineEdit_JoinLines_JoinsTheLineWithTheNextAndPlacesTheCaretAtTheJunction()
	{
		TextEditor editor = CreateEditor("a\n   b\nc", caret: 0);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.JoinLines);

		Assert.AreEqual("a b\nc", editor.Text);
		Assert.AreEqual(1, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLineEdit_DeleteLines_RemovesTheLine()
	{
		TextEditor editor = CreateEditor("a\nbc\nd", caret: 3);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.DeleteLines);

		Assert.AreEqual("a\nd", editor.Text);
		Assert.AreEqual(3, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLineEdit_MoveLinesDown_StepsOverACollapsedFold()
	{
		TextEditor editor = CreateEditor("a\nb\nc\nd\ne", caret: 0);
		var manager = FoldingManager.Install(editor.TextArea);
		FoldingSection fold = manager.CreateFolding(3, 7);

		fold.IsFolded = true;

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.MoveLinesDown);

		Assert.AreEqual("b\nc\nd\na\ne", editor.Text);

		FoldingManager.Uninstall(manager);
	}

	[TestMethod]
	public void ApplyLineEdit_MoveLinesDown_StepsOverAnExpandedFoldOneLineAtATime()
	{
		TextEditor editor = CreateEditor("a\nb\nc\nd\ne", caret: 0);
		var manager = FoldingManager.Install(editor.TextArea);

		manager.CreateFolding(3, 7);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.MoveLinesDown);

		Assert.AreEqual("b\na\nc\nd\ne", editor.Text);

		FoldingManager.Uninstall(manager);
	}

	[TestMethod]
	public void ApplyLineEdit_ThroughAnEditTarget_AppliesTheEditToTheTarget()
	{
		TextEditor editor = CreateEditor("a\nb", caret: 0);
		var target = new FakeEditTarget(editor);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.DuplicateLinesDown, target);

		Assert.AreEqual("a\na\nb", target.Text);
	}

	[TestMethod]
	public void ApplyLineEdit_NullEditor_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => ((CodeEditor)null!).ApplyLineEdit(LineEditKind.DeleteLines));

	[TestMethod]
	public void ApplyLineEdit_UnknownCommand_Throws()
	{
		TextEditor editor = CreateEditor("a", caret: 0);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => editor.GetCodeEditor().ApplyLineEdit((LineEditKind)99));
	}

	[TestMethod]
	public void ApplyLineEdit_InsertLineBelow_StartsALineAtTheIndentationOfTheCaretLineAndPutsTheCaretOnIt()
	{
		TextEditor editor = CreateEditor("  a\nb", caret: 3);

		bool changed = editor.GetCodeEditor().ApplyLineEdit(LineEditKind.InsertLineBelow);

		Assert.IsTrue(changed);
		Assert.AreEqual("  a\n  \nb", editor.Text);
		Assert.AreEqual(6, editor.CaretOffset);
		Assert.AreEqual(0, editor.SelectionLength);
	}

	[TestMethod]
	public void ApplyLineEdit_InsertLineAbove_PutsTheCaretOnTheNewLine()
	{
		TextEditor editor = CreateEditor("a\n\tb", caret: 4);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.InsertLineAbove);

		Assert.AreEqual("a\n\t\n\tb", editor.Text);
		Assert.AreEqual(3, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLineEdit_InsertLineBelow_AsksThePolicyWithTheIndentationUnitOfTheEditor()
	{
		TextEditor editor = CreateEditor("if x then\nb", caret: 9);

		editor.Options.IndentationSize = 2;
		editor.Options.ConvertTabsToSpaces = true;

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.InsertLineBelow, indentationPolicy: new IndentingPolicy());

		Assert.AreEqual("if x then\n  \nb", editor.Text);
		Assert.AreEqual(12, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLineEdit_InsertLineBelow_WithTabsAsTheUnit_IndentsWithATab()
	{
		TextEditor editor = CreateEditor("if x then\nb", caret: 9);

		editor.Options.ConvertTabsToSpaces = false;

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.InsertLineBelow, indentationPolicy: new IndentingPolicy());

		Assert.AreEqual("if x then\n\t\nb", editor.Text);
	}

	[TestMethod]
	public void ApplyLineEdit_InsertLineBelow_IsOneUndoStep()
	{
		TextEditor editor = CreateEditor("a\nb", caret: 0);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.InsertLineBelow);
		editor.Document.UndoStack.Undo();

		Assert.AreEqual("a\nb", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ApplyLineEdit_DeleteToLineEnd_RemovesTheRestOfTheLineAndKeepsTheCaret()
	{
		TextEditor editor = CreateEditor("abcd\nef", caret: 2);

		bool changed = editor.GetCodeEditor().ApplyLineEdit(LineEditKind.DeleteToLineEnd);

		Assert.IsTrue(changed);
		Assert.AreEqual("ab\nef", editor.Text);
		Assert.AreEqual(2, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLineEdit_DeleteToLineEndAtTheEndOfTheText_LeavesTheDocumentAndTheUndoStackUntouched()
	{
		TextEditor editor = CreateEditor("ab", caret: 2);

		bool changed = editor.GetCodeEditor().ApplyLineEdit(LineEditKind.DeleteToLineEnd);

		Assert.IsFalse(changed);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ApplyLineEdit_ToggleCase_ChangesTheWordAtTheCaretAndKeepsTheCaret()
	{
		TextEditor editor = CreateEditor("say hello now", caret: 6);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.ToggleCase);

		Assert.AreEqual("say HELLO now", editor.Text);
		Assert.AreEqual(6, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLineEdit_ToggleCase_OfASelection_KeepsTheSelection()
	{
		TextEditor editor = CreateEditor("ab CD ef", caret: 0, selectionLength: 5);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.ToggleCase);

		Assert.AreEqual("AB CD ef", editor.Text);
		Assert.AreEqual(0, editor.SelectionStart);
		Assert.AreEqual(5, editor.SelectionLength);
	}

	[TestMethod]
	[DataRow(LineEditKind.SortLinesAscending, "b\na\nc", 0, 5, "a\nb\nc", 0, 5)]
	[DataRow(LineEditKind.SortLinesDescending, "b\na\nc", 0, 5, "c\nb\na", 0, 5)]
	[DataRow(LineEditKind.ReverseLines, "a\nb\nc", 0, 5, "c\nb\na", 0, 5)]
	[DataRow(LineEditKind.RemoveDuplicateLines, "a\nb\na", 0, 5, "a\nb", 0, 3)]
	[DataRow(LineEditKind.TrimTrailingWhitespace, "a \nb\t", 0, 5, "a\nb", 0, 3)]
	[DataRow(LineEditKind.ConvertToTitleCase, "foo_bar", 0, 7, "Foo Bar", 0, 7)]
	[DataRow(LineEditKind.ConvertToCamelCase, "foo_bar", 0, 7, "fooBar", 0, 6)]
	[DataRow(LineEditKind.ConvertToSnakeCase, "fooBar", 0, 6, "foo_bar", 0, 7)]
	[DataRow(LineEditKind.ConvertToKebabCase, "fooBar", 0, 6, "foo-bar", 0, 7)]
	[DataRow(LineEditKind.TransposeCharacters, "abcd", 2, 0, "acbd", 3, 0)]
	[DataRow(LineEditKind.TransposeWords, "foo bar", 3, 0, "bar foo", 7, 0)]
	public void ApplyLineEdit_ATransform_ChangesTheTextAndIsOneUndoStep(
		LineEditKind kind,
		string text,
		int selectionStart,
		int selectionLength,
		string expected,
		int expectedSelectionStart,
		int expectedSelectionLength
	)
	{
		TextEditor editor = CreateEditor(text, selectionStart, selectionLength);

		bool changed = editor.GetCodeEditor().ApplyLineEdit(kind);

		Assert.IsTrue(changed);
		Assert.AreEqual(expected, editor.Text);

		// A command that leaves no selection leaves the caret, so the caret stands in for the start of the selection.
		int actualStart = expectedSelectionLength == 0 ? editor.CaretOffset : editor.SelectionStart;

		Assert.AreEqual(expectedSelectionStart, actualStart);
		Assert.AreEqual(expectedSelectionLength, editor.SelectionLength);

		editor.Document.UndoStack.Undo();

		Assert.AreEqual(text, editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ApplyLineEdit_ATransformThatChangesNothing_LeavesTheDocumentAndTheUndoStackUntouched()
	{
		TextEditor editor = CreateEditor("a\nb\nc", caret: 0, selectionLength: 5);

		bool changed = editor.GetCodeEditor().ApplyLineEdit(LineEditKind.SortLinesAscending);

		Assert.IsFalse(changed);
		Assert.AreEqual("a\nb\nc", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	private sealed class IndentingPolicy : IIndentationPolicy
	{
		public EnterAction GetEnterAction(in IndentationRequest request) => EnterAction.Indent;
	}
}
