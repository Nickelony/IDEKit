#if AVALONIAEDIT
using AvaloniaEdit;
using AvaloniaEdit.Folding;
using Nickelony.CodeKit.Editor.LineEditing;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Folding;
using Nickelony.CodeKit.Editor.LineEditing;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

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
	public void ApplyLineEdit_DuplicateDown_CopiesTheLineAndMovesTheCaretToTheCopy()
	{
		TextEditor editor = CreateEditor("a\nbc\nd", caret: 3);

		bool changed = editor.GetCodeEditor().ApplyLineEdit(LineEditKind.DuplicateDown);

		Assert.IsTrue(changed);
		Assert.AreEqual("a\nbc\nbc\nd", editor.Text);
		Assert.AreEqual(6, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLineEdit_MoveUp_SwapsTheLinesAndKeepsTheSelectionOnTheMovedBlock()
	{
		TextEditor editor = CreateEditor("a\nb\nc\nd", caret: 2, selectionLength: 3);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.MoveUp);

		Assert.AreEqual("b\nc\na\nd", editor.Text);
		Assert.AreEqual(0, editor.SelectionStart);
		Assert.AreEqual(3, editor.SelectionLength);
	}

	[TestMethod]
	public void ApplyLineEdit_AMoveIsOneUndoStep()
	{
		TextEditor editor = CreateEditor("a\nb\nc", caret: 2);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.MoveDown);
		editor.Document.UndoStack.Undo();

		Assert.AreEqual("a\nb\nc", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ApplyLineEdit_MoveUpOnTheFirstLine_LeavesTheDocumentAndTheUndoStackUntouched()
	{
		TextEditor editor = CreateEditor("a\nb", caret: 0);

		bool changed = editor.GetCodeEditor().ApplyLineEdit(LineEditKind.MoveUp);

		Assert.IsFalse(changed);
		Assert.AreEqual("a\nb", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ApplyLineEdit_Join_JoinsTheLineWithTheNextAndPlacesTheCaretAtTheJunction()
	{
		TextEditor editor = CreateEditor("a\n   b\nc", caret: 0);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.Join);

		Assert.AreEqual("a b\nc", editor.Text);
		Assert.AreEqual(1, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLineEdit_Delete_RemovesTheLine()
	{
		TextEditor editor = CreateEditor("a\nbc\nd", caret: 3);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.Delete);

		Assert.AreEqual("a\nd", editor.Text);
		Assert.AreEqual(3, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyLineEdit_MoveDown_StepsOverACollapsedFold()
	{
		TextEditor editor = CreateEditor("a\nb\nc\nd\ne", caret: 0);
		FoldingManager manager = FoldingManager.Install(editor.TextArea);
		FoldingSection fold = manager.CreateFolding(3, 7);

		fold.IsFolded = true;

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.MoveDown);

		Assert.AreEqual("b\nc\nd\na\ne", editor.Text);

		FoldingManager.Uninstall(manager);
	}

	[TestMethod]
	public void ApplyLineEdit_MoveDown_StepsOverAnExpandedFoldOneLineAtATime()
	{
		TextEditor editor = CreateEditor("a\nb\nc\nd\ne", caret: 0);
		FoldingManager manager = FoldingManager.Install(editor.TextArea);

		manager.CreateFolding(3, 7);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.MoveDown);

		Assert.AreEqual("b\na\nc\nd\ne", editor.Text);

		FoldingManager.Uninstall(manager);
	}

	[TestMethod]
	public void ApplyLineEdit_ThroughAnEditTarget_AppliesTheEditToTheTarget()
	{
		TextEditor editor = CreateEditor("a\nb", caret: 0);
		var target = new FakeEditTarget(editor);

		editor.GetCodeEditor().ApplyLineEdit(LineEditKind.DuplicateDown, target);

		Assert.AreEqual("a\na\nb", target.Text);
	}

	[TestMethod]
	public void ApplyLineEdit_NullEditor_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => ((CodeEditor)null!).ApplyLineEdit(LineEditKind.Delete));

	[TestMethod]
	public void ApplyLineEdit_UnknownCommand_Throws()
	{
		TextEditor editor = CreateEditor("a", caret: 0);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => editor.GetCodeEditor().ApplyLineEdit((LineEditKind)99));
	}
}
