using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class RenamePreviewBuilderTests
{
	private static readonly DocumentUri First = TestDocumentUris.Of("first.lua");
	private static readonly DocumentUri Second = TestDocumentUris.Of("second.lua");

	private static TextPositionRange Range(int line, int start, int end) => new(new TextPosition(line, start), new TextPosition(line, end));

	[TestMethod]
	public void Build_ShowsEachEditWithItsLineBeforeAndAfter()
	{
		const string Text = "local total = 1\r\nprint(total + total)\r\n";

		var edit = new WorkspaceEdit([
			new TextDocumentEdit(
				First,
				[new TextEdit(Range(1, 6, 11), "sum"), new TextEdit(Range(0, 6, 11), "sum"), new TextEdit(Range(1, 14, 19), "sum")]
			),
		]);

		RenamePreview preview = RenamePreviewBuilder.Build(edit, uri => uri == First ? Text : null);

		RenamePreviewDocument document = Assert.ContainsSingle(preview.Documents);

		Assert.AreEqual(First, document.DocumentUri);
		Assert.AreEqual(3, preview.EditCount);

		// The edits read top to bottom whatever the order of the workspace edit.
		Assert.AreSequenceEqual([Range(0, 6, 11), Range(1, 6, 11), Range(1, 14, 19)], document.Edits.Select(change => change.Range));

		RenamePreviewEdit change = document.Edits[1];

		Assert.AreEqual("total", change.OriginalText);
		Assert.AreEqual("sum", change.NewText);
		Assert.AreEqual("print(total + total)", change.OriginalLine);
		Assert.AreEqual("print(sum + total)", change.ResultLine);
	}

	[TestMethod]
	public void Build_ADocumentWithoutAText_ListsItsEditsWithoutTheOriginalLines()
	{
		var edit = new WorkspaceEdit([new TextDocumentEdit(Second, [new TextEdit(Range(3, 0, 4), "renamed")])]);

		RenamePreview preview = RenamePreviewBuilder.Build(edit, static _ => null);

		RenamePreviewEdit change = Assert.ContainsSingle(Assert.ContainsSingle(preview.Documents).Edits);

		Assert.AreEqual(Range(3, 0, 4), change.Range);
		Assert.AreEqual("renamed", change.NewText);
		Assert.IsNull(change.OriginalText);
		Assert.IsNull(change.OriginalLine);
		Assert.IsNull(change.ResultLine);
	}

	[TestMethod]
	public void Build_AReversedRange_KeepsTheEditWithoutTheOriginalLines()
	{
		var edit = new WorkspaceEdit([
			new TextDocumentEdit(First, [new TextEdit(new TextPositionRange(new TextPosition(0, 4), new TextPosition(0, 1)), "x")]),
		]);

		RenamePreview preview = RenamePreviewBuilder.Build(edit, static _ => "abcdef");

		RenamePreviewEdit change = Assert.ContainsSingle(Assert.ContainsSingle(preview.Documents).Edits);

		Assert.IsNull(change.OriginalText);
		Assert.IsNull(change.ResultLine);
	}

	[TestMethod]
	public void Build_ARangeAcrossLines_JoinsTheStartOfTheFirstLineToTheEndOfTheLast()
	{
		var range = new TextPositionRange(new TextPosition(0, 2), new TextPosition(1, 1));
		var edit = new WorkspaceEdit([new TextDocumentEdit(First, [new TextEdit(range, "-")])]);

		RenamePreview preview = RenamePreviewBuilder.Build(edit, static _ => "abcd\nefgh\nijkl");

		RenamePreviewEdit change = Assert.ContainsSingle(Assert.ContainsSingle(preview.Documents).Edits);

		Assert.AreEqual("cd\ne", change.OriginalText);
		Assert.AreEqual("abcd", change.OriginalLine);
		Assert.AreEqual("ab-fgh", change.ResultLine);
	}

	[TestMethod]
	public void Build_ACharacterPastTheEndOfALine_IsClampedToTheLineLength()
	{
		var edit = new WorkspaceEdit([new TextDocumentEdit(First, [new TextEdit(Range(0, 1, 99), "-")])]);

		RenamePreview preview = RenamePreviewBuilder.Build(edit, static _ => "abc\ndef");

		RenamePreviewEdit change = Assert.ContainsSingle(Assert.ContainsSingle(preview.Documents).Edits);

		Assert.AreEqual("bc", change.OriginalText);
		Assert.AreEqual("abc", change.OriginalLine);
		Assert.AreEqual("a-", change.ResultLine);
	}

	[TestMethod]
	public void Build_ALinePastTheEndOfTheDocument_IsClampedToTheEndOfTheDocument()
	{
		var range = new TextPositionRange(new TextPosition(0, 2), new TextPosition(9, 4));
		var edit = new WorkspaceEdit([new TextDocumentEdit(First, [new TextEdit(range, "-")])]);

		RenamePreview preview = RenamePreviewBuilder.Build(edit, static _ => "abc\ndef");

		RenamePreviewEdit change = Assert.ContainsSingle(Assert.ContainsSingle(preview.Documents).Edits);

		Assert.AreEqual("c\ndef", change.OriginalText);
		Assert.AreEqual("abc", change.OriginalLine);
		Assert.AreEqual("ab-", change.ResultLine);
	}

	[TestMethod]
	public void Build_AnInsertionAtTheEndOfALine_AppendsToTheResultLine()
	{
		var edit = new WorkspaceEdit([new TextDocumentEdit(First, [new TextEdit(Range(0, 3, 3), "!")])]);

		RenamePreview preview = RenamePreviewBuilder.Build(edit, static _ => "abc\ndef");

		RenamePreviewEdit change = Assert.ContainsSingle(Assert.ContainsSingle(preview.Documents).Edits);

		Assert.AreEqual(string.Empty, change.OriginalText);
		Assert.AreEqual("abc!", change.ResultLine);
	}

	[TestMethod]
	public void Build_KeepsTheDocumentsInTheOrderOfTheEdit_AndLeavesOutADocumentWithoutEdits()
	{
		var edit = new WorkspaceEdit([
			new TextDocumentEdit(Second, [new TextEdit(Range(0, 0, 1), "x")]),
			new TextDocumentEdit(First, []),
			new TextDocumentEdit(First, [new TextEdit(Range(0, 0, 1), "y")]),
		]);

		RenamePreview preview = RenamePreviewBuilder.Build(edit, static _ => "a");

		Assert.AreSequenceEqual([Second, First], preview.Documents.Select(document => document.DocumentUri));
		Assert.AreEqual(2, preview.EditCount);
	}

	[TestMethod]
	public void Build_AnEmptyEdit_YieldsAnEmptyPreview()
	{
		RenamePreview preview = RenamePreviewBuilder.Build(new WorkspaceEdit([]), static _ => "a");

		Assert.IsEmpty(preview.Documents);
		Assert.AreEqual(0, preview.EditCount);
	}

	[TestMethod]
	public void Build_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => RenamePreviewBuilder.Build(null!, static _ => null));
		Assert.ThrowsExactly<ArgumentNullException>(() => RenamePreviewBuilder.Build(new WorkspaceEdit([]), null!));
	}

	[TestMethod]
	public void Models_RejectNullMembers()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new RenamePreview(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new RenamePreviewDocument(null!, []));
		Assert.ThrowsExactly<ArgumentNullException>(() => new RenamePreviewDocument(First, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new RenamePreviewEdit(default, null!));
	}
}
