#if AVALONIA
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using Nickelony.CodeKit.Editor.Comments;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Comments;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Editor.Wpf.Text;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the editor application half of block-comment editing: the batch edit, the undo step
/// and the selection restore.
/// </summary>
/// <remarks>
/// The plan itself is covered by the Editor <c>BlockCommentPlannerTests</c>.
/// </remarks>
[STATestClass]
public sealed class BlockCommentServiceTests
{
	private static readonly CommentSyntax s_cLike = new("//", new BlockCommentSyntax("/*", "*/"), StringLiteralStyles.DoubleQuoted);

	[TestMethod]
	public void ApplyEdit_WrapsTheSelectionAndSelectsTheComment()
	{
		var editor = TestHost.CreateEditor("a b c");
		var service = new BlockCommentService();

		editor.Select(2, 1);

		bool changed = service.ApplyEdit(editor.GetCodeEditor(), s_cLike);

		Assert.IsTrue(changed);
		Assert.AreEqual("a /* b */ c", editor.Text);
		Assert.AreEqual("/* b */", editor.SelectedText);
	}

	[TestMethod]
	public void ApplyEdit_ASecondToggle_RestoresTheText()
	{
		var editor = TestHost.CreateEditor("a b c");
		var service = new BlockCommentService();

		editor.Select(2, 1);

		service.ApplyEdit(editor.GetCodeEditor(), s_cLike);
		service.ApplyEdit(editor.GetCodeEditor(), s_cLike);

		Assert.AreEqual("a b c", editor.Text);
		Assert.AreEqual("b", editor.SelectedText);
	}

	[TestMethod]
	public void ApplyEdit_AWrapIsOneUndoStep()
	{
		var editor = TestHost.CreateEditor("a b c");
		var service = new BlockCommentService();

		editor.Document.UndoStack.ClearAll();
		editor.Select(2, 1);

		service.ApplyEdit(editor.GetCodeEditor(), s_cLike);
		editor.Document.UndoStack.Undo();

		Assert.AreEqual("a b c", editor.Text);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void ApplyEdit_ACaretWithNoSelection_InsertsAnEmptyCommentAndPlacesTheCaretInside()
	{
		var editor = TestHost.CreateEditor("ab");
		var service = new BlockCommentService();

		editor.CaretOffset = 1;

		service.ApplyEdit(editor.GetCodeEditor(), s_cLike);

		Assert.AreEqual("a/*  */b", editor.Text);
		Assert.AreEqual(4, editor.CaretOffset);
	}

	[TestMethod]
	public void ApplyEdit_ASyntaxWithNoComment_ChangesNothing()
	{
		var editor = TestHost.CreateEditor("a");
		var service = new BlockCommentService();

		editor.Document.UndoStack.ClearAll();

		bool changed = service.ApplyEdit(editor.GetCodeEditor(), new CommentSyntax(null, null, StringLiteralStyles.None));

		Assert.IsFalse(changed);
		Assert.IsFalse(editor.Document.UndoStack.CanUndo);
	}

	[TestMethod]
	public void TryCreatePlan_ReturnsThePlannedEdits()
	{
		var document = new TextDocument("a b c");
		var service = new BlockCommentService();

		bool created = service.TryCreatePlan(
			snapshot: new TextDocumentSnapshot(document),
			selection: new TextRange(2, 1),
			commentSyntax: s_cLike,
			out BlockCommentPlan plan
		);

		Assert.IsTrue(created);
		Assert.HasCount(2, plan.Edits);
	}

	[TestMethod]
	public void NullArguments_Throw()
	{
		var service = new BlockCommentService();

		Assert.ThrowsExactly<ArgumentNullException>(() => service.ApplyEdit(null!, s_cLike));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			service.TryCreatePlan(snapshot: null!, selection: default, commentSyntax: s_cLike, plan: out _)
		);
	}
}
