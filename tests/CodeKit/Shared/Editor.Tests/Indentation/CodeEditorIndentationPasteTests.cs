#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
public sealed class CodeEditorIndentationPasteTests
{
	private static TextEditor CreateEditor(string text, int caret)
	{
		TextEditor editor = TestHost.CreateEditor(text);

		editor.Select(caret, 0);
		editor.Document.UndoStack.ClearAll();

		return editor;
	}

	[TestMethod]
	public void ReindentPastedText_MovesTheBlockToTheIndentationBeforeTheCaretAndKeepsTheCaretBehindIt()
	{
		TextEditor editor = CreateEditor("    if x then\n  y\nend", caret: 21);

		bool changed = editor.GetCodeEditor().ReindentPastedText(new TextRange(4, 17));

		Assert.IsTrue(changed);
		Assert.AreEqual("    if x then\n      y\n    end", editor.Text);
		Assert.AreEqual(editor.Text.Length, editor.CaretOffset);
	}

	[TestMethod]
	public void ReindentPastedText_IsOneUndoStep()
	{
		TextEditor editor = CreateEditor("    a\n  b\n  c", caret: 13);

		editor.GetCodeEditor().ReindentPastedText(new TextRange(4, 9));
		editor.Document.UndoStack.Undo();

		Assert.AreEqual("    a\n  b\n  c", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ReindentPastedText_WritesTheIndentationInTheStyleOfTheEditor()
	{
		TextEditor editor = CreateEditor("\tx\n    y\n        z", caret: 18);

		editor.Options.ConvertTabsToSpaces = false;
		editor.Options.IndentationSize = 4;

		editor.GetCodeEditor().ReindentPastedText(new TextRange(1, 17));

		Assert.AreEqual("\tx\n\ty\n\t\tz", editor.Text);
	}

	[TestMethod]
	public void ReindentPastedText_AskedForAPolicyThatKeeps_LeavesTheTextAlone()
	{
		TextEditor editor = CreateEditor("[[\n    a\nb", caret: 10);

		bool changed = editor.GetCodeEditor().ReindentPastedText(new TextRange(7, 3), new KeepingPolicy());

		Assert.IsFalse(changed);
		Assert.AreEqual("[[\n    a\nb", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ReindentPastedText_OfOneLine_LeavesTheDocumentAndTheUndoStackUntouched()
	{
		TextEditor editor = CreateEditor("    abc", caret: 7);

		bool changed = editor.GetCodeEditor().ReindentPastedText(new TextRange(4, 3));

		Assert.IsFalse(changed);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ReindentPastedText_KeepsASelectionOnItsText()
	{
		TextEditor editor = CreateEditor("    a\n  b", caret: 0);

		editor.Select(6, 3);
		editor.GetCodeEditor().ReindentPastedText(new TextRange(4, 5));

		Assert.AreEqual("    a\n    b", editor.Text);
		Assert.AreEqual(6, editor.SelectionStart);
		Assert.AreEqual(5, editor.SelectionLength);
	}

	[TestMethod]
	public void ReindentPastedText_NullEditor_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => CodeEditorIndentationExtensions.ReindentPastedText(null!, default));

	private sealed class KeepingPolicy : IIndentationPolicy
	{
		public EnterAction GetEnterAction(in IndentationRequest request) => EnterAction.LeaveUnchanged;
	}
}
