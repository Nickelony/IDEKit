using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class DiffHighlightMapTests
{
	private const string Original = "one\ntwo words here\nthree\n";
	private const string Modified = "one\ntwo other here\ninserted\nthree\n";

	[TestMethod]
	public void ForOriginal_PaintsTheReplacedLinesRemovedAndMarksTheInsertionPoint()
	{
		DiffHighlightMap map = DiffHighlightMap.ForOriginal(LineDiffer.Compare(Original, Modified));

		Assert.AreSequenceEqual(
			[new DiffLineSpan(new LineSpan(1, 1), DiffHighlightKind.Removed)],
			[.. map.LineSpans.Where(span => !span.Lines.IsEmpty)]
		);

		DiffWordSpan word = Assert.ContainsSingle(map.WordSpans);

		Assert.AreEqual(DiffHighlightKind.Removed, word.Kind);
		Assert.AreEqual("words", Original.Substring(word.Range.Offset, word.Range.Length));
	}

	[TestMethod]
	public void ForModified_PaintsTheReplacingLinesAddedAndTheChangedWord()
	{
		DiffHighlightMap map = DiffHighlightMap.ForModified(LineDiffer.Compare(Original, Modified));

		Assert.IsTrue(map.LineSpans.All(span => span.Kind == DiffHighlightKind.Added));
		Assert.AreEqual(2, map.LineSpans.Sum(span => span.Lines.Count));

		// The replaced word, and the break and the word of the inserted line; the final break matches the break that ended the original line.
		Assert.AreSequenceEqual(
			["other", "\ninserted"],
			[.. map.WordSpans.Select(word => Modified.Substring(word.Range.Offset, word.Range.Length))]
		);
	}

	[TestMethod]
	public void ForModified_ADeletion_IsAnEmptySpanOfTheRemovedKind()
	{
		DiffHighlightMap map = DiffHighlightMap.ForModified(LineDiffer.Compare("a\nb\nc\n", "a\nc\n"));

		DiffLineSpan span = Assert.ContainsSingle(map.LineSpans);

		Assert.IsTrue(span.Lines.IsEmpty);
		Assert.AreEqual(1, span.Lines.Start);
		Assert.AreEqual(DiffHighlightKind.Removed, span.Kind);
	}

	[TestMethod]
	public void Create_CopiesTheListsAndEmptyPaintsNothing()
	{
		List<DiffLineSpan> lines = [new DiffLineSpan(new LineSpan(0, 1), DiffHighlightKind.Added)];
		DiffHighlightMap map = DiffHighlightMap.Create(lines, []);

		lines.Clear();

		Assert.HasCount(1, map.LineSpans);
		Assert.IsEmpty(DiffHighlightMap.Empty.LineSpans);
		Assert.IsEmpty(DiffHighlightMap.Empty.WordSpans);
	}

	[TestMethod]
	public void ForOriginal_ANullDiff_Throws()
	{
		Assert.Throws<ArgumentNullException>(() => DiffHighlightMap.ForOriginal(null!));
		Assert.Throws<ArgumentNullException>(() => DiffHighlightMap.ForModified(null!));
		Assert.Throws<ArgumentNullException>(() => DiffHighlightMap.Create(null!, []));
	}
}
