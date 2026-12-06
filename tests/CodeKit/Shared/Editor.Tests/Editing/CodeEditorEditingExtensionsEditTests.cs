using Nickelony.CodeKit.Editor.Editing;
#if AVALONIA
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
public sealed class CodeEditorEditingExtensionsEditTests
{
	[TestMethod]
	public void InsertText_InsertsAtOffsetAndPlacesCaretAfterText()
	{
		var editor = TestHost.CreateEditor("ab");

		editor.GetCodeEditor().InsertText(1, "XY");

		Assert.AreEqual("aXYb", editor.Text);
		Assert.AreEqual(3, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyEdit_ADefaultRequest_ThrowsForTheRequestAndEditsNothing()
	{
		var editor = TestHost.CreateEditor("ab");

		var exception = Assert.ThrowsExactly<ArgumentNullException>(() => editor.GetCodeEditor().ApplyEdit(default));

		Assert.AreEqual("request", exception.ParamName);
		Assert.AreEqual("ab", editor.Text);
	}

	[TestMethod]
	public void InsertText_AndApplyEdit_AreEachOneUndoStep()
	{
		var editor = TestHost.CreateEditor("ab");
		editor.Document.UndoStack.ClearAll();

		editor.GetCodeEditor().InsertText(1, "XY");

		editor.Document.UndoStack.Undo();

		Assert.AreEqual("ab", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);

		editor.GetCodeEditor().ApplyEdit(new TextEditRequest(new TextRange(0, 2), "Z"));

		editor.Document.UndoStack.Undo();

		Assert.AreEqual("ab", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void InsertText_EmptyDocument_InsertsAtStartAndPlacesCaretAfterText()
	{
		var editor = TestHost.CreateEditor(string.Empty);

		editor.GetCodeEditor().InsertText(0, "X");

		Assert.AreEqual("X", editor.Text);
		Assert.AreEqual(1, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyEdit_WithCaretOffsetAfterEdit_PlacesCaretAtRequestedOffset()
	{
		var editor = TestHost.CreateEditor("ab");

		editor.GetCodeEditor().ApplyEdit(new TextEditRequest(new TextRange(1, 0), "X") { CaretOffsetAfterEdit = 1 });

		Assert.AreEqual("aXb", editor.Text);
		Assert.AreEqual(1, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyEdit_ReplacesRequestedRange()
	{
		var editor = TestHost.CreateEditor("abcdef");

		editor.GetCodeEditor().ApplyEdit(new TextEditRequest(new TextRange(1, 3), "X"));

		Assert.AreEqual("aXef", editor.Text);
		Assert.AreEqual(2, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyEdit_EmptyDocument_EmptyRange_InsertsText()
	{
		var editor = TestHost.CreateEditor(string.Empty);

		editor.GetCodeEditor().ApplyEdit(new TextEditRequest(new TextRange(0, 0), "XY"));

		Assert.AreEqual("XY", editor.Text);
		Assert.AreEqual(2, editor.CaretOffset);
	}

	[TestMethod]
	public void InsertText_WithFakeEditTarget_AppliesToTargetAndPublishesEditorDocument()
	{
		var editor = TestHost.CreateEditor("ab");
		var target = new FakeEditTarget(editor);

		editor.GetCodeEditor().InsertText(1, "X", editTarget: target);

		Assert.HasCount(1, target.Operations);

		TextEditOperation operation = target.Operations[0];

		Assert.AreEqual(1, operation.Range.Offset);
		Assert.AreEqual(1, operation.Range.EndOffset);
		Assert.AreEqual("X", operation.NewText);

		// The contract-honoring target publishes the edit to the editor document before returning,
		// so the caret is derived from the updated document.
		Assert.AreEqual("aXb", target.Text);
		Assert.AreEqual("aXb", editor.Text);
		Assert.AreEqual(2, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyEdit_WithNonUpdatingTarget_ClampsCaretAgainstTheStaleDocument()
	{
		var editor = TestHost.CreateEditor("ab");
		var target = new RecordingEditTarget("ab");

		editor.GetCodeEditor().ApplyEdit(new TextEditRequest(new TextRange(1, 0), "XYZ") { CaretOffsetAfterEdit = 100 }, target);

		// The double deliberately does not update the editor document, so the requested caret offset
		// is clamped against the stale editor length instead of the target's post-edit content.
		Assert.AreEqual("ab", editor.Text);
		Assert.AreEqual(2, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyEdit_CaretOffsetAfterEditBeyondDocument_ClampsToTextLength()
	{
		var editor = TestHost.CreateEditor("ab");

		editor.GetCodeEditor().ApplyEdit(new TextEditRequest(new TextRange(1, 0), "X") { CaretOffsetAfterEdit = 100 });

		Assert.AreEqual(3, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyEdit_NegativeCaretOffsetAfterEdit_ClampsToZero()
	{
		var editor = TestHost.CreateEditor("ab");

		editor.GetCodeEditor().ApplyEdit(new TextEditRequest(new TextRange(1, 0), "X") { CaretOffsetAfterEdit = -5 });

		Assert.AreEqual("aXb", editor.Text);
		Assert.AreEqual(0, editor.CaretOffset);
	}

	[TestMethod]
	public void InsertText_OffsetBeyondDocument_ThrowsArgumentOutOfRangeException()
	{
		var editor = TestHost.CreateEditor("ab");

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => editor.GetCodeEditor().InsertText(10, "X"));

		Assert.AreEqual("ab", editor.Text);
		Assert.AreEqual(0, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyEdit_LengthBeyondDocument_ThrowsArgumentOutOfRangeException()
	{
		var editor = TestHost.CreateEditor("ab");

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => editor.GetCodeEditor().ApplyEdit(new TextEditRequest(new TextRange(1, 10), "X")));

		Assert.AreEqual("ab", editor.Text);
	}

	[TestMethod]
	public void InsertText_NegativeOffset_ThrowsArgumentOutOfRangeException()
	{
		var editor = TestHost.CreateEditor("ab");

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => editor.GetCodeEditor().InsertText(-1, "X"));

		Assert.AreEqual("ab", editor.Text);
		Assert.AreEqual(0, editor.CaretOffset);
	}
}
