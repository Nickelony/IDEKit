namespace Nickelony.Toolkit.TextDiff.Tests;

[TestClass]
public sealed class DiffResultTests
{
	private static readonly DiffOptions s_lineOnly = new() { ComputeInlineChanges = false };

	[TestMethod]
	public void GetRevertEdit_RestoresTheOriginalLinesOfOneHunkOnly()
	{
		const string original = "one\ntwo\nthree\nfour\nfive\n";
		const string modified = "one\nTWO\nthree\nfour\nFIVE\n";

		DiffResult result = LineDiffer.Compare(original, modified, s_lineOnly);

		Assert.HasCount(2, result.Hunks);
		Assert.AreEqual("one\ntwo\nthree\nfour\nFIVE\n", result.GetRevertEdit(result.Hunks[0]).ApplyTo(modified));
		Assert.AreEqual("one\nTWO\nthree\nfour\nfive\n", result.GetRevertEdit(result.Hunks[1]).ApplyTo(modified));
	}

	[TestMethod]
	public void GetStageEdit_AcceptsTheModifiedLinesOfOneHunkOnly()
	{
		const string original = "one\ntwo\nthree\nfour\nfive\n";
		const string modified = "one\nTWO\nthree\nfour\nFIVE\n";

		DiffResult result = LineDiffer.Compare(original, modified, s_lineOnly);

		string staged = result.GetStageEdit(result.Hunks[0]).ApplyTo(original);

		Assert.AreEqual("one\nTWO\nthree\nfour\nfive\n", staged);

		// Staging the first hunk leaves exactly the second one to compare.
		DiffResult next = LineDiffer.Compare(staged, modified, s_lineOnly);

		Assert.HasCount(1, next.Hunks);
		Assert.AreEqual(new LineSpan(4, 1), next.Hunks[0].Modified);
	}

	[TestMethod]
	public void GetRevertEdit_OfAnInsertionRemovesTheLinesAndOfADeletionBringsThemBack()
	{
		DiffResult insertion = LineDiffer.Compare("a\nc\n", "a\nb\nc\n", s_lineOnly);
		DiffResult deletion = LineDiffer.Compare("a\nb\nc\n", "a\nc\n", s_lineOnly);

		Assert.AreEqual("a\nc\n", insertion.GetRevertEdit(insertion.Hunks[0]).ApplyTo("a\nb\nc\n"));
		Assert.AreEqual("a\nb\nc\n", deletion.GetRevertEdit(deletion.Hunks[0]).ApplyTo("a\nc\n"));
	}

	[TestMethod]
	public void GetRevertEdit_OfALastLineWithoutATerminator_ReproducesTheOriginalBytes()
	{
		DiffResult result = LineDiffer.Compare("a\nb", "a\nb\nc", s_lineOnly);

		Assert.AreEqual("a\nb", DiffTestHelpers.RevertAll(result, "a\nb\nc"));
		Assert.AreEqual("a\nb\nc", DiffTestHelpers.StageAll(result, "a\nb"));
	}

	[TestMethod]
	public void GetRevertEdit_OfAHunkThatBelongsToAnotherDiff_Throws()
	{
		DiffResult small = LineDiffer.Compare("a\n", "b\n", s_lineOnly);
		var foreign = new DiffHunk(new LineSpan(10, 1), new LineSpan(10, 1), []);

		Assert.Throws<ArgumentOutOfRangeException>(() => small.GetRevertEdit(foreign));
		Assert.Throws<ArgumentNullException>(() => small.GetRevertEdit(null!));
	}

	[TestMethod]
	public void GetModifiedSpan_ReportsOffsetsOfTheCompareLines()
	{
		DiffResult result = LineDiffer.Compare("a\nb\nc\n", "a\nBB\nc\n", s_lineOnly);

		Assert.AreEqual(new CharacterSpan(2, 3), result.GetModifiedSpan(result.Hunks[0].Modified));
		Assert.AreEqual(new CharacterSpan(2, 2), result.GetOriginalSpan(result.Hunks[0].Original));
	}

	[TestMethod]
	public void FindNextAndPreviousHunkIndex_WalkTheHunksFromALine()
	{
		DiffResult result = LineDiffer.Compare("1\n2\n3\n4\n5\n6\n7\n", "1\nX\n3\n4\nY\n6\n7\n", s_lineOnly);

		Assert.AreEqual(0, result.FindNextHunkIndex(0));
		Assert.AreEqual(1, result.FindNextHunkIndex(1));
		Assert.AreEqual(-1, result.FindNextHunkIndex(4));
		Assert.AreEqual(-1, result.FindPreviousHunkIndex(1));
		Assert.AreEqual(0, result.FindPreviousHunkIndex(2));
		Assert.AreEqual(1, result.FindPreviousHunkIndex(6));
	}

	[TestMethod]
	public void FindHunkIndexAtModifiedLine_FindsTheCoveringHunkOrTheDeletionBeforeTheLine()
	{
		DiffResult result = LineDiffer.Compare("a\nb\nc\nd\n", "a\nX\nY\nd\n", s_lineOnly);
		DiffResult deletion = LineDiffer.Compare("a\nb\nc\n", "a\nc\n", s_lineOnly);

		Assert.AreEqual(-1, result.FindHunkIndexAtModifiedLine(0));
		Assert.AreEqual(0, result.FindHunkIndexAtModifiedLine(2));
		Assert.AreEqual(-1, result.FindHunkIndexAtModifiedLine(3));
		Assert.AreEqual(0, deletion.FindHunkIndexAtModifiedLine(1));
	}

	[TestMethod]
	public void MapLine_MapsAcrossHunksOfDifferentSizesForScrollingTwoViewsTogether()
	{
		// Two lines become four after line 1, so the lines below shift by two.
		DiffResult result = LineDiffer.Compare("a\nb\nc\nd\n", "a\nP\nQ\nR\nS\nd\n", s_lineOnly);

		Assert.AreEqual(0, result.MapOriginalLineToModified(0));
		Assert.AreEqual(1, result.MapOriginalLineToModified(1));
		Assert.AreEqual(2, result.MapOriginalLineToModified(2));
		Assert.AreEqual(5, result.MapOriginalLineToModified(3));
		Assert.AreEqual(3, result.MapModifiedLineToOriginal(5));
		Assert.AreEqual(2, result.MapModifiedLineToOriginal(4));
	}

	[TestMethod]
	public void Compare_WithMovedBlocks_ReportsABlockRemovedInOnePlaceAndAddedInAnother()
	{
		string[] block = ["    var first = Compute(alpha);\n", "    var second = Compute(beta);\n", "    return first + second;\n"];

		string[] middle = [.. Enumerable.Range(1, 5).Select(index => $"middle line number {index}\n")];

		// The middle is longer than the block, so the longest common subsequence keeps the middle and reports the block as moved.
		string[] original = ["start\n", .. block, .. middle, "end\n"];
		string[] modified = ["start\n", .. middle, .. block, "end\n"];

		DiffResult result = LineDiffer.Compare(original, modified, new DiffOptions { DetectMovedBlocks = true });

		MovedBlock moved = Assert.ContainsSingle(result.MovedBlocks);

		Assert.AreEqual(new LineSpan(1, 3), moved.Original);
		Assert.AreEqual(new LineSpan(6, 3), moved.Modified);
	}

	[TestMethod]
	public void Compare_ShortOrTrivialBlocks_AreNoMoves()
	{
		string[] middle = [.. Enumerable.Range(1, 5).Select(index => $"middle line number {index}\n")];

		string[] original = ["start\n", "}\n", "}\n", "}\n", .. middle, "end\n"];
		string[] modified = ["start\n", .. middle, "}\n", "}\n", "}\n", "end\n"];

		Assert.IsEmpty(LineDiffer.Compare(original, modified, new DiffOptions { DetectMovedBlocks = true }).MovedBlocks);
		Assert.IsEmpty(LineDiffer.Compare(original, modified).MovedBlocks);
	}

	[TestMethod]
	public void DiffEdit_ApplyTo_RejectsARunOutsideTheText()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new DiffEdit(2, 5, "x").ApplyTo("abc"));
		Assert.Throws<ArgumentOutOfRangeException>(() => new DiffEdit(-1, 0, "x").ApplyTo("abc"));
		Assert.Throws<ArgumentNullException>(() => new DiffEdit(0, 0, "x").ApplyTo(null!));
		Assert.AreEqual("aXc", new DiffEdit(1, 1, "X").ApplyTo("abc"));
	}

	[TestMethod]
	public void DiffEdit_ApplyTo_RejectsARunWithANegativeLength()
	{
		var exception = Assert.Throws<ArgumentOutOfRangeException>(() => new DiffEdit(3, -1, "x").ApplyTo("abcdef"));

		Assert.AreEqual("Length", exception.ParamName);
	}

	[TestMethod]
	public void GetOriginalSpanAndGetModifiedSpan_LinesPastTheText_NameTheLinesParameter()
	{
		DiffResult result = LineDiffer.Compare("a\nb\n", "a\nc\n", s_lineOnly);
		var pastTheText = new LineSpan(1, 5);

		var original = Assert.Throws<ArgumentOutOfRangeException>(() => result.GetOriginalSpan(pastTheText));
		var modified = Assert.Throws<ArgumentOutOfRangeException>(() => result.GetModifiedSpan(pastTheText));

		Assert.AreEqual("lines", original.ParamName);
		Assert.AreEqual("lines", modified.ParamName);
	}

	[TestMethod]
	public void GetRevertEdit_AndGetStageEdit_OfAForeignHunk_NameTheHunkParameter()
	{
		DiffResult small = LineDiffer.Compare("a\n", "b\n", s_lineOnly);
		var foreign = new DiffHunk(new LineSpan(10, 1), new LineSpan(10, 1), []);

		var revert = Assert.Throws<ArgumentOutOfRangeException>(() => small.GetRevertEdit(foreign));
		var stage = Assert.Throws<ArgumentOutOfRangeException>(() => small.GetStageEdit(foreign));

		Assert.AreEqual("hunk", revert.ParamName);
		Assert.AreEqual("hunk", stage.ParamName);
	}
}
