using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Verifies that the selection source reports the caret, selection and document of an editor,
/// and raises its notifications for the events the controller depends on. The controller that consumes the source
/// is covered by the controller tests.
/// </summary>
[TestClass]
public sealed class CodeActionEditorContextSourceTests
{
	private const string Text = "one\ntwo\nthree";

	[TestMethod]
	public void Capture_WithSelection_ReportsTheDocumentTextTheCaretAndTheSelectedRange()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new CodeActionEditorContextSource(editor);

		editor.SetSelection(2, 3);

		CodeActionEditorContext? context = source.Capture();

		Assert.IsNotNull(context);
		Assert.AreEqual(Text, context.GetText());
		Assert.AreEqual(editor.CaretOffset, context.CaretOffset);
		Assert.AreEqual(new TextRange(2, 3), context.Range);
	}

	[TestMethod]
	public void Capture_SelectionWithCaretAtItsStart_ReportsTheSelectedRange()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new CodeActionEditorContextSource(editor);

		// The selection spans 2..5 while the caret sits at its start.
		editor.SetSelection(2, 3);
		editor.CaretOffset = 2;

		CodeActionEditorContext? context = source.Capture();

		Assert.IsNotNull(context);
		Assert.AreEqual(2, context.CaretOffset);
		Assert.AreEqual(new TextRange(2, 3), context.Range);
	}

	[TestMethod]
	public void Capture_EmptySelection_CollapsesTheSelectionToTheCaret()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new CodeActionEditorContextSource(editor);

		editor.CaretOffset = 5;

		CodeActionEditorContext? context = source.Capture();

		Assert.IsNotNull(context);
		Assert.AreEqual(5, context.CaretOffset);
		Assert.AreEqual(new TextRange(5, 0), context.Range);
	}

	[TestMethod]
	public void Capture_DocumentEditedAfterwards_StillReportsTheCapturedText()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new CodeActionEditorContextSource(editor);

		CodeActionEditorContext? context = source.Capture();

		editor.Edit(0, 0, "zero ");

		// The context carries a snapshot, so a request that is still being built sees the text its offsets refer to.
		Assert.IsNotNull(context);
		Assert.AreEqual(Text, context.GetText());
	}

	[TestMethod]
	public void Capture_WithoutDocument_ReturnsNull()
	{
		var editor = new FakeBufferCodeEditor("one");

		using var source = new CodeActionEditorContextSource(editor);

		editor.ReplaceDocument(null);

		Assert.IsNull(source.Capture());
	}

	[TestMethod]
	public void CaretLineNumber_FollowsTheCaretAndIsNullWithoutADocument()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new CodeActionEditorContextSource(editor);

		Assert.AreEqual(1, source.CaretLineNumber);

		editor.CaretOffset = 4;
		Assert.AreEqual(2, source.CaretLineNumber);

		editor.CaretOffset = editor.TextLength;
		Assert.AreEqual(3, source.CaretLineNumber);

		editor.ReplaceDocument(null);
		Assert.IsNull(source.CaretLineNumber);
	}

	[TestMethod]
	public void Changed_CaretMove_IsRaised()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new CodeActionEditorContextSource(editor);

		int changedCount = 0;
		source.Changed += (_, _) => changedCount++;

		editor.CaretOffset = 4;

		Assert.AreNotEqual(0, changedCount);
	}

	[TestMethod]
	public void Changed_SelectionChange_IsRaised()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new CodeActionEditorContextSource(editor);

		int changedCount = 0;
		source.Changed += (_, _) => changedCount++;

		editor.SetSelection(1, 2);

		Assert.AreNotEqual(0, changedCount);
	}

	[TestMethod]
	public void Changed_DocumentEdit_IsRaisedWithoutMovingTheCaret()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new CodeActionEditorContextSource(editor);

		editor.CaretOffset = editor.TextLength;

		int changedCount = 0;
		source.Changed += (_, _) => changedCount++;

		// An edit on another line leaves the caret position and the selection alone, so only the content notification can raise the change.
		editor.Edit(0, 0, "zero ");

		Assert.AreNotEqual(0, changedCount);
	}

	[TestMethod]
	public void DocumentReplaced_DocumentSwap_IsRaisedOncePerSwap()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new CodeActionEditorContextSource(editor);

		int replacedCount = 0;
		source.DocumentReplaced += (_, _) => replacedCount++;

		editor.ReplaceDocument("alpha\nbeta");

		Assert.AreEqual(1, replacedCount);

		editor.ReplaceDocument("gamma");

		Assert.AreEqual(2, replacedCount);
	}

	[TestMethod]
	public void DocumentReplaced_Handler_FindsTheNewDocumentAttachedAlready()
	{
		var editor = new FakeBufferCodeEditor(Text);

		using var source = new CodeActionEditorContextSource(editor);

		int changedDuringHandler = 0;
		string? capturedText = null;

		source.DocumentReplaced += (_, _) =>
		{
			capturedText = source.Capture()?.GetText();

			// An edit made while the handler runs reaches Changed. The edit lands at the end of the text, away from the caret at the start, so only
			// the content notification can raise the change.
			source.Changed += (_, _) => changedDuringHandler++;
			editor.Edit(editor.TextLength, 0, "x");
		};

		editor.ReplaceDocument("alpha\nbeta");

		Assert.AreEqual("alpha\nbeta", capturedText);
		Assert.AreNotEqual(0, changedDuringHandler);
	}

	[TestMethod]
	public void Dispose_DetachesFromTheCaretTheSelectionTheTextAndTheDocuments()
	{
		var editor = new FakeBufferCodeEditor(Text);

		var source = new CodeActionEditorContextSource(editor);

		int changedCount = 0;
		int replacedCount = 0;

		source.Changed += (_, _) => changedCount++;
		source.DocumentReplaced += (_, _) => replacedCount++;

		source.Dispose();

		editor.CaretOffset = 4;
		editor.SetSelection(1, 2);
		editor.Edit(0, 0, "zero ");
		editor.ReplaceDocument("alpha");

		Assert.AreEqual(0, changedCount);
		Assert.AreEqual(0, replacedCount);
	}
}
