using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class InlineDiffDocumentBuilderTests
{
	private static InlineDiffDocument Build(string original, string modified) =>
		InlineDiffDocumentBuilder.Build(LineDiffer.Compare(original, modified));

	[TestMethod]
	public void Build_ShowsTheRemovedLinesAboveTheLinesThatReplaceThem()
	{
		InlineDiffDocument document = Build("one\ntwo\nthree\n", "one\nTWO\nthree\n");

		Assert.AreEqual("one\ntwo\nTWO\nthree\n", document.Text[.."one\ntwo\nTWO\nthree\n".Length]);

		Assert.AreSequenceEqual(
			[
				new InlineDiffLine(InlineDiffLineKind.Unchanged, 0, 0),
				new InlineDiffLine(InlineDiffLineKind.Removed, 1, -1),
				new InlineDiffLine(InlineDiffLineKind.Added, -1, 1),
				new InlineDiffLine(InlineDiffLineKind.Unchanged, 2, 2),
				new InlineDiffLine(InlineDiffLineKind.Unchanged, 3, 3),
			],

			[.. document.Lines]
		);
	}

	[TestMethod]
	public void Build_PaintsTheRemovedAndAddedLinesAndTheChangedWordsInTheUnifiedText()
	{
		InlineDiffDocument document = Build("let a = first;\n", "let a = second;\n");

		Assert.AreSequenceEqual(
			[new DiffLineSpan(new LineSpan(0, 1), DiffHighlightKind.Removed), new DiffLineSpan(new LineSpan(1, 1), DiffHighlightKind.Added)],
			[.. document.Highlights.LineSpans]
		);

		Assert.HasCount(2, document.Highlights.InlineSpans);

		foreach (DiffInlineSpan word in document.Highlights.InlineSpans)
		{
			string painted = document.Text.Substring(word.Range.Offset, word.Range.Length);
			Assert.AreEqual(word.Kind == DiffHighlightKind.Removed ? "first" : "second", painted);
		}
	}

	[TestMethod]
	public void Build_AnUnterminatedLastLineBeforeAddedLines_GetsATerminatorSoEveryLineIsOneEditorLine()
	{
		InlineDiffDocument document = Build("a\nb", "a\nB\nc");

		string[] editorLines = document.Text.Split('\n');

		Assert.AreEqual(document.Lines.Count, editorLines.Length);
		Assert.AreEqual("a\nb\nB\nc", document.Text);
	}

	[TestMethod]
	public void Build_AnInsertionAndADeletion_ShowOnlyTheAddedOrRemovedLines()
	{
		InlineDiffDocument insertion = Build("a\nc\n", "a\nb\nc\n");
		InlineDiffDocument deletion = Build("a\nb\nc\n", "a\nc\n");

		Assert.IsTrue(insertion.Lines.Any(line => line.Kind == InlineDiffLineKind.Added && line.ModifiedLineIndex == 1));
		Assert.IsFalse(insertion.Lines.Any(line => line.Kind == InlineDiffLineKind.Removed));
		Assert.IsTrue(deletion.Lines.Any(line => line.Kind == InlineDiffLineKind.Removed && line.OriginalLineIndex == 1));
		Assert.IsFalse(deletion.Lines.Any(line => line.Kind == InlineDiffLineKind.Added));
		Assert.IsEmpty(insertion.Highlights.InlineSpans);
	}

	[TestMethod]
	public void Build_IdenticalTexts_ShowTheTextAsItIs()
	{
		InlineDiffDocument document = Build("a\nb\n", "a\nb\n");

		Assert.AreEqual("a\nb\n", document.Text);
		Assert.IsEmpty(document.Highlights.LineSpans);
		Assert.IsTrue(document.Lines.All(line => line.Kind == InlineDiffLineKind.Unchanged));
	}

	[TestMethod]
	public void Build_ALineTypedAfterAFinalNewline_KeepsTheEmptyLineAndTheNewLineApart()
	{
		InlineDiffDocument document = Build("a\nb\n", "a\nb\nc");

		Assert.AreEqual("a\nb\n\nc", document.Text);

		Assert.AreSequenceEqual(
			[
				new InlineDiffLine(InlineDiffLineKind.Unchanged, 0, 0),
				new InlineDiffLine(InlineDiffLineKind.Unchanged, 1, 1),
				new InlineDiffLine(InlineDiffLineKind.Removed, 2, -1),
				new InlineDiffLine(InlineDiffLineKind.Added, -1, 2),
			],

			[.. document.Lines]
		);

		Assert.AreSequenceEqual(
			[new DiffLineSpan(new LineSpan(2, 1), DiffHighlightKind.Removed), new DiffLineSpan(new LineSpan(3, 1), DiffHighlightKind.Added)],
			[.. document.Highlights.LineSpans]
		);
	}

	[TestMethod]
	[DataRow("a\nb\n", "a\nb\nc")]
	[DataRow("a\nb\nc", "a\nb\n")]
	[DataRow("a\n", "")]
	[DataRow("", "a\n")]
	[DataRow("a\n", "b\n")]
	[DataRow("a\nb\n", "a\nB\nc\n")]
	[DataRow("x\n\n", "x\ny")]
	public void Build_HoldsOneEditorLineForEveryEntryOfLines(string original, string modified)
	{
		InlineDiffDocument document = Build(original, modified);
		Assert.AreEqual(document.Lines.Count, document.Text.Split('\n').Length);
	}

	[TestMethod]
	public void Build_ANullDiff_Throws() => Assert.Throws<ArgumentNullException>(() => InlineDiffDocumentBuilder.Build(null!));
}
