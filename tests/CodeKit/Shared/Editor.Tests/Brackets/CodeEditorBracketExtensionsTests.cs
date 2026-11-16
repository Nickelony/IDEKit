#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Brackets;
using Nickelony.CodeKit.Editor.Scanning;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Brackets;
using Nickelony.CodeKit.Editor.Scanning;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
public sealed class CodeEditorBracketExtensionsTests
{
	private static readonly CommentSyntax s_luaLike = new("--", null, StringLiteralStyles.DoubleQuoted);

	private static TextEditor CreateEditor(string text, int caret, int selectionLength = 0)
	{
		TextEditor editor = TestHost.CreateEditor(text);
		editor.Select(caret, selectionLength);

		return editor;
	}

	[TestMethod]
	public void MoveToMatchingBracket_FromBeforeAnOpener_LandsBeforeTheCloser()
	{
		TextEditor editor = CreateEditor("f(a, (b))", caret: 1);

		bool moved = editor.GetCodeEditor().MoveToMatchingBracket(s_luaLike);

		Assert.IsTrue(moved);
		Assert.AreEqual(8, editor.CaretOffset);
		Assert.AreEqual(0, editor.SelectionLength);
	}

	[TestMethod]
	public void MoveToMatchingBracket_FromAfterACloser_LandsAfterTheOpener()
	{
		TextEditor editor = CreateEditor("f(a, (b))", caret: 9);

		editor.GetCodeEditor().MoveToMatchingBracket(s_luaLike);

		Assert.AreEqual(2, editor.CaretOffset);
	}

	[TestMethod]
	public void MoveToMatchingBracket_CalledTwice_GoesBack()
	{
		TextEditor editor = CreateEditor("f(a, (b))", caret: 1);

		editor.GetCodeEditor().MoveToMatchingBracket(s_luaLike);
		editor.GetCodeEditor().MoveToMatchingBracket(s_luaLike);

		Assert.AreEqual(1, editor.CaretOffset);
	}

	[TestMethod]
	public void MoveToMatchingBracket_ClearsTheSelection()
	{
		TextEditor editor = CreateEditor("{ a }", caret: 0, selectionLength: 2);

		editor.CaretOffset = 0;
		editor.GetCodeEditor().MoveToMatchingBracket(s_luaLike);

		Assert.AreEqual(4, editor.CaretOffset);
		Assert.AreEqual(0, editor.SelectionLength);
	}

	[TestMethod]
	public void MoveToMatchingBracket_SkipsABracketInAStringAndInAComment()
	{
		TextEditor editor = CreateEditor("(\")\" -- )\n)", caret: 0);

		editor.GetCodeEditor().MoveToMatchingBracket(s_luaLike);

		Assert.AreEqual(10, editor.CaretOffset);
	}

	[TestMethod]
	public void MoveToMatchingBracket_WhenTheCaretTouchesNoBracket_ChangesNothing()
	{
		TextEditor editor = CreateEditor("(a)  b", caret: 4, selectionLength: 1);

		bool moved = editor.GetCodeEditor().MoveToMatchingBracket(s_luaLike);

		Assert.IsFalse(moved);
		Assert.AreEqual(4, editor.SelectionStart);
		Assert.AreEqual(1, editor.SelectionLength);
	}

	[TestMethod]
	public void MoveToMatchingBracket_WhenTheBracketHasNoPartner_ChangesNothing()
	{
		TextEditor editor = CreateEditor("(a", caret: 0);

		Assert.IsFalse(editor.GetCodeEditor().MoveToMatchingBracket(s_luaLike));
		Assert.AreEqual(0, editor.CaretOffset);
	}

	[TestMethod]
	public void MoveToMatchingBracket_AnUnmatchedBracketAfterTheCaret_UsesTheMatchedOneBeforeIt()
	{
		TextEditor editor = CreateEditor("(a)}", caret: 3);

		Assert.IsTrue(editor.GetCodeEditor().MoveToMatchingBracket(s_luaLike));
		Assert.AreEqual(1, editor.CaretOffset);
	}

	[TestMethod]
	public void MoveToMatchingBracket_NullEditor_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => CodeEditorBracketExtensions.MoveToMatchingBracket(null!, s_luaLike));
}
