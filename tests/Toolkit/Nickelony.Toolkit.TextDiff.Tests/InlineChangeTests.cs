namespace Nickelony.Toolkit.TextDiff.Tests;

[TestClass]
public sealed class InlineChangeTests
{
	private static string Slice(string text, CharacterSpan span) => text.Substring(span.Start, span.Length);

	[TestMethod]
	public void Compare_AChangedWord_IsOneChangeOverThatWord()
	{
		const string original = "let value = compute(first, second);\n";
		const string modified = "let value = compute(first, third);\n";

		DiffHunk hunk = Assert.ContainsSingle(LineDiffer.Compare(original, modified).Hunks);
		InlineChange change = Assert.ContainsSingle(hunk.InlineChanges);

		Assert.AreEqual("second", Slice(original, change.Original));
		Assert.AreEqual("third", Slice(modified, change.Modified));
	}

	[TestMethod]
	public void Compare_ACharacterModeChange_ReportsOnlyTheCharactersThatDiffer()
	{
		const string original = "color\n";
		const string modified = "colors\n";

		DiffHunk hunk = Assert.ContainsSingle(
			LineDiffer.Compare(original, modified, new DiffOptions { InlineMode = InlineDiffMode.Character }).Hunks
		);

		InlineChange change = Assert.ContainsSingle(hunk.InlineChanges);

		Assert.IsTrue(change.Original.IsEmpty);
		Assert.AreEqual("s", Slice(modified, change.Modified));
	}

	[TestMethod]
	public void Compare_AWordModeChange_HighlightsTheWholeWordWhereCharacterModeHighlightsAPart()
	{
		const string original = "color\n";
		const string modified = "colors\n";

		DiffHunk hunk = Assert.ContainsSingle(LineDiffer.Compare(original, modified).Hunks);
		InlineChange change = Assert.ContainsSingle(hunk.InlineChanges);

		Assert.AreEqual("color", Slice(original, change.Original));
		Assert.AreEqual("colors", Slice(modified, change.Modified));
	}

	[TestMethod]
	public void Compare_OffsetsAreAbsoluteInTheTextOfEachSide()
	{
		const string original = "first\nsecond line\nlast\n";
		const string modified = "first\nsecond text\nlast\n";

		InlineChange change = Assert.ContainsSingle(Assert.ContainsSingle(LineDiffer.Compare(original, modified).Hunks).InlineChanges);

		Assert.AreEqual(original.IndexOf("line", StringComparison.Ordinal), change.Original.Start);
		Assert.AreEqual(modified.IndexOf("text", StringComparison.Ordinal), change.Modified.Start);
	}

	[TestMethod]
	public void Compare_AHunkWithUnequalLineCounts_StillPairsTheSharedWords()
	{
		const string original = "alpha beta\n";
		const string modified = "alpha\nbeta gamma\n";

		DiffHunk hunk = Assert.ContainsSingle(LineDiffer.Compare(original, modified).Hunks);

		// "alpha" and "beta" survive as unchanged words across the new line break, and only the break and "gamma" are changes.
		Assert.IsTrue(hunk.InlineChanges.Count >= 1);
		Assert.IsFalse(hunk.InlineChanges.Any(change => Slice(original, change.Original).Contains("alpha", StringComparison.Ordinal)));
		Assert.IsFalse(hunk.InlineChanges.Any(change => Slice(modified, change.Modified).Contains("alpha", StringComparison.Ordinal)));
		Assert.IsTrue(hunk.InlineChanges.Any(change => Slice(modified, change.Modified).Contains("gamma", StringComparison.Ordinal)));
	}

	[TestMethod]
	public void Compare_TwoChangesSeparatedByOneSpace_JoinIntoOne()
	{
		const string original = "one two three\n";
		const string modified = "uno dos three\n";

		InlineChange change = Assert.ContainsSingle(Assert.ContainsSingle(LineDiffer.Compare(original, modified).Hunks).InlineChanges);

		Assert.AreEqual("one two", Slice(original, change.Original));
		Assert.AreEqual("uno dos", Slice(modified, change.Modified));
	}

	[TestMethod]
	public void Compare_InsertionsAndDeletions_CarryNoInlineChanges()
	{
		DiffResult result = LineDiffer.Compare(["a\n"], ["a\n", "b\n"]);
		Assert.IsEmpty(Assert.ContainsSingle(result.Hunks).InlineChanges);
	}

	[TestMethod]
	public void Compare_WithoutInlineChanges_LeavesTheListEmpty()
	{
		DiffResult result = LineDiffer.Compare("a b\n", "a c\n", new DiffOptions { ComputeInlineChanges = false });
		Assert.IsEmpty(Assert.ContainsSingle(result.Hunks).InlineChanges);
	}

	[TestMethod]
	public void Compare_AllWhitespaceMode_DoesNotHighlightWhitespace()
	{
		const string original = "x = foo(a)\n";
		const string modified = "x=foo( b )\n";

		DiffHunk hunk = Assert.ContainsSingle(
			LineDiffer.Compare(original, modified, new DiffOptions { Comparison = LineComparisonMode.IgnoreAllWhitespace }).Hunks
		);

		InlineChange change = Assert.ContainsSingle(hunk.InlineChanges);

		Assert.AreEqual("a", Slice(original, change.Original));
		Assert.AreEqual("b", Slice(modified, change.Modified));
	}

	[TestMethod]
	public void Compare_AHunkTooLargeForTheInlineSearch_CarriesNoInlineChanges()
	{
		string original = string.Concat(Enumerable.Range(0, 3_000).Select(index => $"old {index} a b c\n"));
		string modified = string.Concat(Enumerable.Range(0, 3_000).Select(index => $"new {index} a b c\n"));

		DiffHunk hunk = Assert.ContainsSingle(LineDiffer.Compare(original, modified).Hunks);

		Assert.IsEmpty(hunk.InlineChanges);
	}
}
