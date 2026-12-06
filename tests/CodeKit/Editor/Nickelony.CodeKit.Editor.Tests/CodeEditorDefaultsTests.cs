using Nickelony.CodeKit.Testing;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Pins the members of <see cref="CodeEditor"/> that have a default over the abstract ones, so a derived editor
/// keeps compiling and behaves the same without overriding them.
/// </summary>
[TestClass]
public sealed class CodeEditorDefaultsTests
{
	[TestMethod]
	public void Caret_IsTheZeroBasedPositionOfTheOneBasedLineAndColumn()
	{
		var editor = new FakeCodeEditor(10, 10, 10);

		editor.MoveCaret(lineNumber: 3, columnNumber: 5);

		Assert.AreEqual(new TextPosition(Line: 2, Character: 4), editor.Caret);
	}

	[TestMethod]
	public void Caret_OfTheFirstColumnOfTheFirstLine_IsTheOrigin()
	{
		var editor = new FakeCodeEditor(10);

		Assert.AreEqual(new TextPosition(0, 0), editor.Caret);
	}

	[TestMethod]
	public void MoveCaret_WithAPosition_MovesToTheOneBasedLineAndColumn()
	{
		var editor = new FakeCodeEditor(10, 10, 10);

		editor.MoveCaret(new TextPosition(Line: 1, Character: 7));

		Assert.AreSequenceEqual(["move:2:8"], editor.Log);
		Assert.AreEqual(new TextPosition(1, 7), editor.Caret);
	}

	[TestMethod]
	public void SetSelection_WithARange_ForwardsTheOffsetAndTheLengthToTheAbstractMember()
	{
		var editor = new FakeCodeEditor(10, 10);

		editor.SetSelection(new TextRange(offset: 4, length: 3));

		Assert.AreSequenceEqual(["set:4:3"], editor.Log);
	}
}
