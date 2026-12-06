using System.Diagnostics;
using System.Globalization;

namespace Nickelony.Toolkit.TextDiff.Tests;

[TestClass]
public sealed class LineDifferTests
{
	private static readonly DiffOptions s_lineOnly = new() { ComputeInlineChanges = false };

	[TestMethod]
	public void Compare_IdenticalTexts_ReturnsNoHunk()
	{
		DiffResult result = LineDiffer.Compare(["a\n", "b"], ["a\n", "b"]);

		Assert.IsEmpty(result.Hunks);
		Assert.IsFalse(result.HasChanges);
		Assert.IsFalse(result.HitTimeout);
	}

	[TestMethod]
	public void Compare_AReplacementAnInsertionAndADeletion_ReturnsOneHunkEachInLineOrder()
	{
		DiffResult result = LineDiffer.Compare(["a", "b", "c", "d", "e"], ["A", "b", "new", "c", "e"], s_lineOnly);

		Assert.AreSequenceEqual(
			[(new LineSpan(0, 1), new LineSpan(0, 1)), (new LineSpan(2, 0), new LineSpan(2, 1)), (new LineSpan(3, 1), new LineSpan(4, 0))],
			[.. result.Hunks.Select(hunk => (hunk.Original, hunk.Modified))]
		);

		Assert.IsTrue(result.Hunks[1].IsInsertion);
		Assert.IsTrue(result.Hunks[2].IsDeletion);
	}

	[TestMethod]
	public void Compare_TheClassicMyersExample_ReportsAMinimalEdit()
	{
		// ABCABBA against CBABAC: the longest common subsequence has four lines, so a minimal edit deletes three and inserts two.
		string[] original = ["A", "B", "C", "A", "B", "B", "A"];
		string[] modified = ["C", "B", "A", "B", "A", "C"];

		DiffResult result = LineDiffer.Compare(original, modified, s_lineOnly);

		Assert.AreEqual(3, result.Hunks.Sum(hunk => hunk.Original.Count));
		Assert.AreEqual(2, result.Hunks.Sum(hunk => hunk.Modified.Count));
		Assert.AreEqual(4, DiffTestHelpers.CountLongestCommonSubsequence(original, modified));
	}

	[TestMethod]
	public void Compare_EmptySides_ReportOneHunkOverTheOtherSide()
	{
		Assert.AreSequenceEqual([new LineSpan(0, 2)], [.. LineDiffer.Compare([], ["a", "b"]).Hunks.Select(hunk => hunk.Modified)]);
		Assert.AreSequenceEqual([new LineSpan(0, 2)], [.. LineDiffer.Compare(["a", "b"], []).Hunks.Select(hunk => hunk.Original)]);
		Assert.IsEmpty(LineDiffer.Compare([], []).Hunks);
	}

	[TestMethod]
	public void Compare_EmptyTexts_CountOneEmptyLine()
	{
		DiffResult result = LineDiffer.Compare(string.Empty, "abc");

		Assert.HasCount(1, result.OriginalLines);
		Assert.HasCount(1, result.ModifiedLines);
		Assert.HasCount(1, result.Hunks);
		Assert.IsEmpty(LineDiffer.Compare(string.Empty, string.Empty).Hunks);
	}

	[TestMethod]
	public void Compare_EveryLineDifferent_ReportsOneHunkOverEverything()
	{
		DiffResult result = LineDiffer.Compare(DiffTestHelpers.Lines(50, "old"), DiffTestHelpers.Lines(60, "new"), s_lineOnly);

		DiffHunk hunk = Assert.ContainsSingle(result.Hunks);

		Assert.AreEqual(new LineSpan(0, 50), hunk.Original);
		Assert.AreEqual(new LineSpan(0, 60), hunk.Modified);
	}

	[TestMethod]
	public void Compare_AmbiguousDuplicateLines_MatchesTheCommonSuffixFirst()
	{
		// Both modified lines could match the trailing "a", and the common suffix is aligned first, so the inserted first "a" is the change.
		DiffResult result = LineDiffer.Compare(["x", "a"], ["a", "a"], s_lineOnly);
		Assert.AreSequenceEqual([1], DiffTestHelpers.ChangedModifiedLines(result));
	}

	[TestMethod]
	public void Compare_ADeletionOnly_CoversNoModifiedLine()
	{
		DiffResult result = LineDiffer.Compare(["a", "b", "c"], ["a", "c"], s_lineOnly);

		Assert.IsEmpty(DiffTestHelpers.ChangedModifiedLines(result));
		Assert.IsTrue(Assert.ContainsSingle(result.Hunks).IsDeletion);
	}

	[TestMethod]
	public void Compare_SmallRandomInputs_MatchTheMinimalEditDistanceAndReplayOnTheTexts()
	{
		var random = new Random(20260914);
		string[] alphabet = ["a\n", "b\n", "c\n"];

		for (int iteration = 0; iteration < 2000; iteration++)
		{
			string[] original = [.. Enumerable.Range(0, random.Next(0, 9)).Select(_ => alphabet[random.Next(alphabet.Length)])];
			string[] modified = [.. Enumerable.Range(0, random.Next(0, 9)).Select(_ => alphabet[random.Next(alphabet.Length)])];

			DiffResult result = LineDiffer.Compare(original, modified, s_lineOnly);
			string message = $"original=[{string.Join(',', original)}] modified=[{string.Join(',', modified)}]";

			Assert.IsFalse(result.HitTimeout, message);

			int common = DiffTestHelpers.CountLongestCommonSubsequence(original, modified);

			Assert.AreEqual(original.Length - common, result.Hunks.Sum(hunk => hunk.Original.Count), message);
			Assert.AreEqual(modified.Length - common, result.Hunks.Sum(hunk => hunk.Modified.Count), message);

			Assert.AreEqual(string.Concat(original), DiffTestHelpers.RevertAll(result, string.Concat(modified)), message);
			Assert.AreEqual(string.Concat(modified), DiffTestHelpers.StageAll(result, string.Concat(original)), message);
		}
	}

	[TestMethod]
	[DataRow(LineComparisonMode.Exact)]
	[DataRow(LineComparisonMode.IgnoreLineTerminators)]
	[DataRow(LineComparisonMode.IgnoreTrailingWhitespace)]
	[DataRow(LineComparisonMode.IgnoreSurroundingWhitespace)]
	[DataRow(LineComparisonMode.IgnoreAllWhitespace)]
	public void Compare_ALineWithoutATerminatorBeforeAddedLines_IsAHunkInEveryMode(LineComparisonMode mode)
	{
		const string Original = "a\nb";
		const string Modified = "a\nb\nc";

		DiffResult result = LineDiffer.Compare(Original, Modified, new DiffOptions { Comparison = mode });

		Assert.AreEqual(Modified, DiffTestHelpers.StageAll(result, Original));
		Assert.AreEqual(Original, DiffTestHelpers.RevertAll(result, Modified));
	}

	[TestMethod]
	[DataRow(LineComparisonMode.Exact)]
	[DataRow(LineComparisonMode.IgnoreLineTerminators)]
	[DataRow(LineComparisonMode.IgnoreTrailingWhitespace)]
	[DataRow(LineComparisonMode.IgnoreSurroundingWhitespace)]
	[DataRow(LineComparisonMode.IgnoreAllWhitespace)]
	public void Compare_SmallRandomTextsInEveryMode_StageAllAndRevertAllLeaveTheTextsEqualUnderTheMode(LineComparisonMode mode)
	{
		var random = new Random(20261112);
		var options = new DiffOptions { Comparison = mode, ComputeInlineChanges = false };

		string[] terminated = ["a\n", "a  \n", "  a\n", "a\r\n", "b\n", "b  \n", "\n", "  \n"];
		string[] unterminated = ["a", "a  ", "b", "  ", string.Empty];

		string CreateText()
		{
			string lines = string.Concat(Enumerable.Range(0, random.Next(0, 7)).Select(_ => terminated[random.Next(terminated.Length)]));
			return random.Next(2) == 0 ? lines : lines + unterminated[random.Next(unterminated.Length)];
		}

		for (int iteration = 0; iteration < 3000; iteration++)
		{
			string original = CreateText();
			string modified = CreateText();

			DiffResult result = LineDiffer.Compare(original, modified, options);

			string staged = DiffTestHelpers.StageAll(result, original);
			string reverted = DiffTestHelpers.RevertAll(result, modified);
			string message = $"mode={mode} original={DiffTestHelpers.Escape(original)} modified={DiffTestHelpers.Escape(modified)}";

			Assert.IsFalse(LineDiffer.Compare(staged, modified, options).HasChanges, $"{message} staged={DiffTestHelpers.Escape(staged)}");
			Assert.IsFalse(LineDiffer.Compare(reverted, original, options).HasChanges, $"{message} reverted={DiffTestHelpers.Escape(reverted)}");

			if (mode == LineComparisonMode.Exact)
			{
				Assert.AreEqual(modified, staged, message);
				Assert.AreEqual(original, reverted, message);
			}
		}
	}

	[TestMethod]
	public void Compare_HunksNeverTouch()
	{
		DiffResult result = LineDiffer.Compare(["a", "b", "c", "d", "e", "f"], ["a", "X", "c", "Y", "e", "Z"], s_lineOnly);

		for (int index = 1; index < result.Hunks.Count; index++)
		{
			Assert.IsLessThan(result.Hunks[index].Original.Start, result.Hunks[index - 1].Original.End);
			Assert.IsLessThan(result.Hunks[index].Modified.Start, result.Hunks[index - 1].Modified.End);
		}
	}

	[TestMethod]
	public void Compare_LineTerminatorDifferences_AreChangesUnlessTheModeIgnoresThem()
	{
		const string original = "a\r\nb\r\nc";
		const string modified = "a\nb\nc";

		Assert.HasCount(1, LineDiffer.Compare(original, modified, s_lineOnly).Hunks);
		Assert.IsEmpty(LineDiffer.Compare(original, modified, new DiffOptions { Comparison = LineComparisonMode.IgnoreLineTerminators }).Hunks);
	}

	[TestMethod]
	[DataRow(LineComparisonMode.Exact, 1)]
	[DataRow(LineComparisonMode.IgnoreLineTerminators, 1)]
	[DataRow(LineComparisonMode.IgnoreTrailingWhitespace, 0)]
	[DataRow(LineComparisonMode.IgnoreSurroundingWhitespace, 0)]
	[DataRow(LineComparisonMode.IgnoreAllWhitespace, 0)]
	public void Compare_TrailingWhitespace_IsIgnoredFromTheTrailingMode(LineComparisonMode mode, int hunkCount)
	{
		DiffResult result = LineDiffer.Compare("a\nb  \nc", "a\nb\nc", new DiffOptions { Comparison = mode });
		Assert.HasCount(hunkCount, result.Hunks);
	}

	[TestMethod]
	[DataRow(LineComparisonMode.IgnoreTrailingWhitespace, 1)]
	[DataRow(LineComparisonMode.IgnoreSurroundingWhitespace, 0)]
	[DataRow(LineComparisonMode.IgnoreAllWhitespace, 0)]
	public void Compare_LeadingWhitespace_IsIgnoredFromTheSurroundingMode(LineComparisonMode mode, int hunkCount)
	{
		DiffResult result = LineDiffer.Compare("a\n  b\nc", "a\nb\nc", new DiffOptions { Comparison = mode });
		Assert.HasCount(hunkCount, result.Hunks);
	}

	[TestMethod]
	[DataRow(LineComparisonMode.IgnoreSurroundingWhitespace, 1)]
	[DataRow(LineComparisonMode.IgnoreAllWhitespace, 0)]
	public void Compare_InnerWhitespace_IsIgnoredFromTheAllMode(LineComparisonMode mode, int hunkCount)
	{
		DiffResult result = LineDiffer.Compare("a\nx = 1\nc", "a\nx=1\nc", new DiffOptions { Comparison = mode });
		Assert.HasCount(hunkCount, result.Hunks);
	}

	[TestMethod]
	public void Compare_AWhitespaceModeKeepsTheExactTextOnTheHunk()
	{
		DiffResult result = LineDiffer.Compare("a  \nb\n", "a\nB\n", new DiffOptions { Comparison = LineComparisonMode.IgnoreTrailingWhitespace });

		DiffHunk hunk = Assert.ContainsSingle(result.Hunks);

		Assert.AreEqual(new LineSpan(1, 1), hunk.Modified);

		// The reverted hunk restores its own line, and the line that only differed in whitespace stays as the modified text has it.
		Assert.AreEqual("a\nb\n", DiffTestHelpers.RevertAll(result, "a\nB\n"));
	}

	[TestMethod]
	public void Compare_ALargeDocumentWithScatteredEdits_IsExactAndInTime()
	{
		const int lineCount = 300_000;
		string[] original = new string[lineCount];

		for (int index = 0; index < lineCount; index++)
			original[index] = (index % 512).ToString(CultureInfo.InvariantCulture) + "\n";

		string[] modified = (string[])original.Clone();

		modified[100_000] = "changed one\n";
		modified[200_000] = "changed two\n";

		var stopwatch = Stopwatch.StartNew();
		DiffResult result = LineDiffer.Compare(original, modified, s_lineOnly);
		stopwatch.Stop();

		Assert.IsFalse(result.HitTimeout);
		Assert.AreSequenceEqual([100_001, 200_001], DiffTestHelpers.ChangedModifiedLines(result));
		Assert.IsLessThan(TimeSpan.FromSeconds(20), stopwatch.Elapsed);
	}

	[TestMethod]
	public void Compare_ADocumentWithManyEdits_ReportsOneHunkPerEdit()
	{
		string[] original = DiffTestHelpers.Lines(60_000);
		string[] modified = (string[])original.Clone();

		for (int index = 100; index < modified.Length; index += 1_000)
			modified[index] = "edited\n";

		DiffResult result = LineDiffer.Compare(original, modified);

		Assert.IsFalse(result.HitTimeout);
		Assert.HasCount(60, result.Hunks);
	}

	[TestMethod]
	public void Compare_ABudgetThatExpires_KeepsTheMatchesItFoundAndSaysSo()
	{
		string[] prefix = DiffTestHelpers.Lines(100, "prefix");
		string[] suffix = DiffTestHelpers.Lines(100, "suffix");

		string[] original = [.. prefix, .. DiffTestHelpers.Lines(20_000, "old"), .. suffix];
		string[] modified = [.. prefix, .. DiffTestHelpers.Lines(20_000, "new"), .. suffix];

		DiffResult result = LineDiffer.Compare(
			original,
			modified,
			new DiffOptions { MaxComputationTime = TimeSpan.Zero, ComputeInlineChanges = false }
		);

		Assert.IsTrue(result.HitTimeout);

		DiffHunk hunk = Assert.ContainsSingle(result.Hunks);

		Assert.AreEqual(new LineSpan(100, 20_000), hunk.Original);
		Assert.AreEqual(new LineSpan(100, 20_000), hunk.Modified);
	}

	[TestMethod]
	public void Compare_AHardComparisonUnderAShortBudget_ReturnsACorrectCoarseDiffQuickly()
	{
		var random = new Random(7);

		string[] original = [.. Enumerable.Range(0, 60_000).Select(_ => random.Next(1_000).ToString(CultureInfo.InvariantCulture) + "\n")];
		string[] modified = [.. Enumerable.Range(0, 60_000).Select(_ => random.Next(1_000).ToString(CultureInfo.InvariantCulture) + "\n")];

		var stopwatch = Stopwatch.StartNew();

		DiffResult result = LineDiffer.Compare(
			original,
			modified,
			new DiffOptions { MaxComputationTime = TimeSpan.FromMilliseconds(300), ComputeInlineChanges = false }
		);

		stopwatch.Stop();

		Assert.IsTrue(result.HitTimeout);
		Assert.IsLessThan(TimeSpan.FromSeconds(15), stopwatch.Elapsed);

		string originalText = string.Concat(original);
		string modifiedText = string.Concat(modified);

		Assert.AreEqual(originalText, DiffTestHelpers.RevertAll(result, modifiedText));
		Assert.AreEqual(modifiedText, DiffTestHelpers.StageAll(result, originalText));
	}

	[TestMethod]
	public void Compare_AnInfiniteBudget_NeverReportsATimeout()
	{
		DiffResult result = LineDiffer.Compare("a\nb\n", "a\nc\n", new DiffOptions { MaxComputationTime = Timeout.InfiniteTimeSpan });
		Assert.IsFalse(result.HitTimeout);
	}

	[TestMethod]
	public void Compare_ABudgetPastTheRangeOfTheClock_MeansNoLimit()
	{
		string[] original = [.. DiffTestHelpers.Lines(100, "prefix"), .. DiffTestHelpers.Lines(2_000, "old"), .. DiffTestHelpers.Lines(100, "suffix")];
		string[] modified = [.. DiffTestHelpers.Lines(100, "prefix"), .. DiffTestHelpers.Lines(2_000, "new"), .. DiffTestHelpers.Lines(100, "suffix")];

		foreach (TimeSpan budget in new[] { TimeSpan.MaxValue, TimeSpan.FromDays(365 * 100), Timeout.InfiniteTimeSpan })
		{
			DiffResult result = LineDiffer.Compare(original, modified, new DiffOptions { MaxComputationTime = budget, ComputeInlineChanges = false });

			Assert.IsFalse(result.HitTimeout, budget.ToString());
		}
	}

	[TestMethod]
	public void DiffOptions_ANegativeBudget_Throws() =>
		Assert.Throws<ArgumentOutOfRangeException>(() => new DiffOptions { MaxComputationTime = TimeSpan.FromSeconds(-1) });

	[TestMethod]
	public void Compare_ANullSide_Throws()
	{
		Assert.Throws<ArgumentNullException>(() => LineDiffer.Compare((string)null!, "a"));
		Assert.Throws<ArgumentNullException>(() => LineDiffer.Compare("a", (string)null!));
		Assert.Throws<ArgumentNullException>(() => LineDiffer.Compare((IReadOnlyList<string>)null!, ["a"]));
		Assert.Throws<ArgumentNullException>(() => LineDiffer.Compare(["a", null!], ["a"]));
	}
}
