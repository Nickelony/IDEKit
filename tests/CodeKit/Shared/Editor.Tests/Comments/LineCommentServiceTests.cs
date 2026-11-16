#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using Nickelony.CodeKit.Editor.Comments;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Comments;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.Editor.Wpf.Text;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the editor application half of line-comment editing: the editor document edit, the edit-target routing,
/// the no-op skip, and the selection restore.
/// </summary>
/// <remarks>
/// The edit computation itself is covered by the Editor <c>LineCommentPlannerTests</c>.
/// </remarks>
[STATestClass]
public sealed class LineCommentServiceTests
{
	private static readonly CommentSyntax s_doubleSlashSyntax = new("//", null, StringLiteralStyles.None);

	[TestMethod]
	public void TryCreateEdit_DocumentWithoutText_ReturnsFalse()
	{
		var document = new TextDocument(string.Empty);
		var service = new LineCommentService();

		bool created = service.TryCreateEdit(
			snapshot: new TextDocumentSnapshot(document),
			selection: new TextRange(0, 0),
			commentSyntax: s_doubleSlashSyntax,
			action: LineCommentActionKind.Comment,
			spacing: LineCommentSpacingStyle.SpaceAfterDelimiter,
			placement: LineCommentPlacementMode.AtLineIndentation,
			out LineCommentEdit edit
		);

		Assert.IsFalse(created);
		Assert.AreEqual(default, edit);
	}

	[TestMethod]
	public void TryCreateEdit_NoLineCommentDelimiter_ReturnsFalse()
	{
		var document = new TextDocument("first");
		var service = new LineCommentService();
		var syntaxWithoutLineComments = new CommentSyntax(null, null, StringLiteralStyles.None);

		bool created = service.TryCreateEdit(
			snapshot: new TextDocumentSnapshot(document),
			selection: new TextRange(0, document.TextLength),
			commentSyntax: syntaxWithoutLineComments,
			action: LineCommentActionKind.Comment,
			spacing: LineCommentSpacingStyle.SpaceAfterDelimiter,
			placement: LineCommentPlacementMode.AtLineIndentation,
			out LineCommentEdit edit
		);

		Assert.IsFalse(created);
		Assert.AreEqual(default, edit);
	}

	[TestMethod]
	public void TryCreateEdit_CommentTransformation_ReturnsThePlannedEdit()
	{
		var document = new TextDocument("first" + "\r\n" + "  second");
		var service = new LineCommentService();

		bool created = service.TryCreateEdit(
			snapshot: new TextDocumentSnapshot(document),
			selection: new TextRange(0, document.TextLength),
			commentSyntax: s_doubleSlashSyntax,
			action: LineCommentActionKind.Comment,
			spacing: LineCommentSpacingStyle.SpaceAfterDelimiter,
			placement: LineCommentPlacementMode.AtLineIndentation,
			out LineCommentEdit edit
		);

		Assert.IsTrue(created);
		Assert.AreEqual(0, edit.ReplaceRange.Offset);
		Assert.AreEqual(document.TextLength, edit.ReplaceRange.Length);
		Assert.AreEqual("// first" + "\r\n" + "  // second", edit.NewText);
	}

	[TestMethod]
	public void TryCreateEdit_NoOpTransformation_ReturnsAnEditWithIdenticalText()
	{
		var document = new TextDocument("first");
		var service = new LineCommentService();

		// Removing a delimiter the line does not have leaves the text unchanged; the planner still
		// reports the edit, and ApplyEdit is what skips the identical replacement.
		bool created = service.TryCreateEdit(
			snapshot: new TextDocumentSnapshot(document),
			selection: new TextRange(0, document.TextLength),
			commentSyntax: s_doubleSlashSyntax,
			action: LineCommentActionKind.Uncomment,
			spacing: LineCommentSpacingStyle.SpaceAfterDelimiter,
			placement: LineCommentPlacementMode.AtLineIndentation,
			out LineCommentEdit edit
		);

		Assert.IsTrue(created);
		Assert.AreEqual("first", edit.NewText);
	}

	[TestMethod]
	public void ApplyEdit_CommentsSelectedLines()
	{
		var editor = TestHost.CreateEditor("first" + "\r\n" + "  second");
		var service = new LineCommentService();

		editor.SelectAll();
		service.ApplyEdit(editor.GetCodeEditor(), s_doubleSlashSyntax, LineCommentActionKind.Comment);

		string expected = "// first" + "\r\n" + "  // second";

		Assert.AreEqual(expected, editor.Text);
		Assert.AreEqual(0, editor.SelectionStart);
		Assert.AreEqual(expected, editor.SelectedText);
	}

	[TestMethod]
	public void ApplyEdit_NoLineCommentDelimiter_LeavesDocumentUnchanged()
	{
		var editor = TestHost.CreateEditor("first");
		var service = new LineCommentService();
		var syntaxWithoutLineComments = new CommentSyntax(null, null, StringLiteralStyles.None);

		editor.SelectAll();
		service.ApplyEdit(editor.GetCodeEditor(), syntaxWithoutLineComments, LineCommentActionKind.Comment);

		Assert.AreEqual("first", editor.Text);
	}

	[TestMethod]
	public void ApplyEdit_WithFakeEditTarget_AppliesOperationAndPublishesEditorDocument()
	{
		var editor = TestHost.CreateEditor("first" + "\r\n" + "  second");
		var service = new LineCommentService();
		var target = new FakeEditTarget(editor);

		int originalLength = editor.Document.TextLength;

		editor.SelectAll();

		service.ApplyEdit(
			editor: editor.GetCodeEditor(),
			commentSyntax: s_doubleSlashSyntax,
			action: LineCommentActionKind.Comment,
			editTarget: target
		);

		Assert.HasCount(1, target.Operations);

		TextEditOperation operation = target.Operations[0];
		string expected = "// first" + "\r\n" + "  // second";

		Assert.AreEqual(0, operation.Range.Offset);
		Assert.AreEqual(originalLength, operation.Range.EndOffset);
		Assert.AreEqual(expected, operation.NewText);

		// The contract-honoring target publishes the edit to the editor document before returning,
		// so the restored selection is derived from the updated document.
		Assert.AreEqual(expected, target.Text);
		Assert.AreEqual(expected, editor.Text);
		Assert.AreEqual(expected, editor.SelectedText);
	}

	[TestMethod]
	public void ApplyEdit_CollapsedCaret_CommentsTheCaretLine()
	{
		var editor = TestHost.CreateEditor("first" + "\r\n" + "second");
		var service = new LineCommentService();

		editor.CaretOffset = editor.Document.GetLineByNumber(2).Offset + 2;

		service.ApplyEdit(editor.GetCodeEditor(), s_doubleSlashSyntax, LineCommentActionKind.Comment);

		Assert.AreEqual("first" + "\r\n" + "// second", editor.Text);
		Assert.AreEqual("// second", editor.SelectedText);
	}

	[TestMethod]
	public void ApplyEdit_WithEditorTarget_EditsDocument()
	{
		var editor = TestHost.CreateEditor("first" + "\r\n" + "second");
		var service = new LineCommentService();

		editor.SelectAll();

		service.ApplyEdit(
			editor: editor.GetCodeEditor(),
			commentSyntax: s_doubleSlashSyntax,
			action: LineCommentActionKind.Comment,
			editTarget: new TextEditorEditTarget(editor)
		);

		string expected = "// first" + "\r\n" + "// second";

		Assert.AreEqual(expected, editor.Text);
		Assert.AreEqual(expected, editor.SelectedText);
	}

	[TestMethod]
	public void ApplyEdit_WithNonContractTarget_KeepsDocumentAndClampsSelection()
	{
		var editor = TestHost.CreateEditor("first" + "\r\n" + "second");
		var service = new LineCommentService();
		var target = new RecordingEditTarget();

		editor.SelectAll();

		service.ApplyEdit(
			editor: editor.GetCodeEditor(),
			commentSyntax: s_doubleSlashSyntax,
			action: LineCommentActionKind.Comment,
			editTarget: target
		);

		// The target deliberately violates the contract by not publishing the edit to the editor
		// document; the documented behavior is that the document keeps its content while the restored
		// selection is clamped to the stale document length.
		Assert.HasCount(1, target.Operations);
		Assert.AreEqual("first" + "\r\n" + "second", editor.Text);
		Assert.AreEqual(0, editor.SelectionStart);
		Assert.AreEqual(editor.Document.TextLength, editor.SelectionLength);
	}

	[TestMethod]
	public void ApplyEdit_UncommentWithoutDelimiter_LeavesDocumentAndUndoStackUntouched()
	{
		var editor = TestHost.CreateEditor("first\r\nsecond");

		editor.Document.UndoStack.ClearAll();
		editor.Select(0, editor.Document.TextLength);

		var service = new LineCommentService();

		service.ApplyEdit(editor.GetCodeEditor(), s_doubleSlashSyntax, LineCommentActionKind.Uncomment);

		Assert.AreEqual("first\r\nsecond", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ApplyEdit_CommentTransformation_IsASingleUndoUnit()
	{
		var editor = TestHost.CreateEditor("first\r\nsecond");
		var service = new LineCommentService();

		editor.Document.UndoStack.ClearAll();
		editor.SelectAll();

		service.ApplyEdit(editor.GetCodeEditor(), s_doubleSlashSyntax, LineCommentActionKind.Comment);

		Assert.AreEqual("// first\r\n// second", editor.Text);
		Assert.IsTrue(editor.Document.UndoStack.CanUndo, "The comment transformation must be undoable.");

		// The transformation of both lines is applied as one edit, so a single undo restores the original
		// text and empties the undo stack.
		editor.Document.UndoStack.Undo();

		Assert.AreEqual("first\r\nsecond", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void TryCreateEdit_WithoutSpaceAfterDelimiter_ReturnsTheBareDelimiterEdit()
	{
		var document = new TextDocument("first" + "\r\n" + "  second");
		var service = new LineCommentService();

		bool created = service.TryCreateEdit(
			snapshot: new TextDocumentSnapshot(document),
			selection: new TextRange(0, document.TextLength),
			commentSyntax: s_doubleSlashSyntax,
			action: LineCommentActionKind.Comment,
			spacing: LineCommentSpacingStyle.DelimiterOnly,
			placement: LineCommentPlacementMode.AtLineIndentation,
			out LineCommentEdit edit
		);

		Assert.IsTrue(created);
		Assert.AreEqual("//first" + "\r\n" + "  //second", edit.NewText);
	}

	[TestMethod]
	public void ApplyEdit_WithoutSpaceAfterDelimiter_CommentsBareAndUncommentsRoundTrip()
	{
		var editor = TestHost.CreateEditor("first" + "\r\n" + "  second");
		var service = new LineCommentService();

		editor.SelectAll();

		service.ApplyEdit(
			editor: editor.GetCodeEditor(),
			commentSyntax: s_doubleSlashSyntax,
			action: LineCommentActionKind.Comment,
			spacing: LineCommentSpacingStyle.DelimiterOnly
		);

		string expected = "//first" + "\r\n" + "  //second";

		Assert.AreEqual(expected, editor.Text);
		Assert.AreEqual(expected, editor.SelectedText);

		// Uncommenting removes the delimiter plus one following space when one is present, whatever the
		// spacing, so the bare form round-trips as well.
		service.ApplyEdit(
			editor: editor.GetCodeEditor(),
			commentSyntax: s_doubleSlashSyntax,
			action: LineCommentActionKind.Uncomment,
			spacing: LineCommentSpacingStyle.DelimiterOnly
		);

		Assert.AreEqual("first" + "\r\n" + "  second", editor.Text);
	}

	[TestMethod]
	public void ApplyEdit_SelectionInsideASurrogatePair_CommentsTheLineAndPreservesThePair()
	{
		// The emoji is an astral character (a UTF-16 surrogate pair); a caret is allowed to sit between
		// its two code units, and the line transform must rewrite the whole line without splitting it.
		var editor = TestHost.CreateEditor("a\U0001F600b\r\nsecond");
		var service = new LineCommentService();

		editor.CaretOffset = 2;

		service.ApplyEdit(editor.GetCodeEditor(), s_doubleSlashSyntax, LineCommentActionKind.Comment);

		const string expected = "// a\U0001F600b\r\nsecond";

		Assert.AreEqual(expected, editor.Text);
		Assert.AreEqual("// a\U0001F600b", editor.SelectedText);

		// The pair is intact after the line is rewritten with its delimiter prefix.
		Assert.IsTrue(char.IsSurrogatePair(editor.Text, 4), "The surrogate pair must survive the edit.");
	}

	[TestMethod]
	public void ApplyEdit_AtMinimumIndentation_AlignsTheDelimitersOfTheSelectedLines()
	{
		var editor = TestHost.CreateEditor("    a\n  b");
		var service = new LineCommentService();

		editor.Select(0, editor.Text.Length);

		service.ApplyEdit(
			editor: editor.GetCodeEditor(),
			commentSyntax: s_doubleSlashSyntax,
			action: LineCommentActionKind.Comment,
			placement: LineCommentPlacementMode.AtMinimumIndentation
		);

		Assert.AreEqual("  //   a\n  // b", editor.Text);
	}
}
