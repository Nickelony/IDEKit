#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Formatting;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Formatting;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
public sealed class CodeEditorFormattingExtensionsTests
{
	private static readonly SavePassOptions s_everything = new()
	{
		InsertFinalNewline = true,
		TrimTrailingWhitespace = true,
		LineTerminator = LineTerminatorStyle.Lf,
	};

	private static TextEditor CreateEditor(string text, int caret, int selectionLength = 0)
	{
		TextEditor editor = TestHost.CreateEditor(text);
		editor.Select(caret, selectionLength);
		editor.Document.UndoStack.ClearAll();

		return editor;
	}

	[TestMethod]
	public void ApplySavePass_AFileWithTrailingSpacesNoFinalNewlineAndMixedEndings_GetsTheConfiguredResultAndKeepsTheCaretLine()
	{
		TextEditor editor = CreateEditor("a  \r\nb  \nc \rd  ", caret: 7);

		bool changed = editor.GetCodeEditor().ApplySavePass(s_everything);

		Assert.IsTrue(changed);
		Assert.AreEqual("a\nb  \nc\nd\n", editor.Text);
		Assert.AreEqual(4, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplySavePass_ALiteralLineAndTheCaretLineOfAnotherView_KeepTheirTrailingWhitespace()
	{
		TextEditor editor = CreateEditor("a  \nb  \nc  \nd  ", caret: 0);

		// The caret of the editor is on line 1, line 3 begins inside a literal so line 2 ends inside it, and another view has its caret on line 3.
		SavePassOptions options = s_everything with { LiteralLineNumbers = new HashSet<int> { 3 }, ExtraCaretOffsets = [10] };

		bool changed = editor.GetCodeEditor().ApplySavePass(options);

		Assert.IsTrue(changed);
		Assert.AreEqual("a  \nb  \nc  \nd\n", editor.Text);
	}

	[TestMethod]
	public void ApplySavePass_IsOneUndoStep()
	{
		TextEditor editor = CreateEditor("a  \r\nb  \nc", caret: 0);

		editor.GetCodeEditor().ApplySavePass(s_everything);
		editor.Document.UndoStack.Undo();

		Assert.AreEqual("a  \r\nb  \nc", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ApplySavePass_ACaretAtTheEndOfTheText_StaysBeforeTheFinalNewline()
	{
		TextEditor editor = CreateEditor("a\nb", caret: 3);

		editor.GetCodeEditor().ApplySavePass(new SavePassOptions { InsertFinalNewline = true });

		Assert.AreEqual("a\nb\n", editor.Text);
		Assert.AreEqual(3, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplySavePass_ASelection_KeepsItsTextAndItsDirection()
	{
		TextEditor editor = CreateEditor("a  \nbc  \nd", caret: 0);
		editor.Select(4, 3);

		editor.GetCodeEditor().ApplySavePass(s_everything);

		Assert.AreEqual("a\nbc  \nd\n", editor.Text);
		Assert.AreEqual(2, editor.SelectionStart);
		Assert.AreEqual(3, editor.SelectionLength);
	}

	[TestMethod]
	public void ApplySavePass_AFinalNewlineForATextWithNoTerminator_TakesTheChosenTerminator()
	{
		TextEditor editor = CreateEditor("ab", caret: 0);

		using IDisposable choice = editor.GetCodeEditor().UseLineTerminator(LineTerminatorStyle.CrLf);

		editor.GetCodeEditor().ApplySavePass(new SavePassOptions { InsertFinalNewline = true });

		Assert.AreEqual("ab\r\n", editor.Text);
	}

	[TestMethod]
	public void ApplySavePass_ATextThatHasTheFormAlready_LeavesTheDocumentAndTheUndoStackUntouched()
	{
		TextEditor editor = CreateEditor("a\nb\n", caret: 0);

		bool changed = editor.GetCodeEditor().ApplySavePass(s_everything);

		Assert.IsFalse(changed);
		Assert.AreEqual("a\nb\n", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ApplySavePass_NullArguments_Throw()
	{
		TextEditor editor = CreateEditor("a", caret: 0);

		Assert.ThrowsExactly<ArgumentNullException>(() => CodeEditorFormattingExtensions.ApplySavePass(null!, s_everything));
		Assert.ThrowsExactly<ArgumentNullException>(() => editor.GetCodeEditor().ApplySavePass(null!));
	}
}
