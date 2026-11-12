using System.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class SnippetConstructScannerTests
{
	[TestMethod]
	public void FindEnd_AClosedConstruct_ReturnsItsCloseBrace()
	{
		const string snippet = "${1:ab}";

		Assert.AreEqual(6, new SnippetConstructScanner(snippet).FindEnd(contentStartIndex: 2, endIndex: snippet.Length, out bool hasCloseBrace));
		Assert.IsTrue(hasCloseBrace);
	}

	[TestMethod]
	public void FindEnd_NestedConstructs_ReturnEachOwnCloseBrace()
	{
		const string snippet = "${1:${2:x}y}";

		var scanner = new SnippetConstructScanner(snippet);

		Assert.AreEqual(11, scanner.FindEnd(2, snippet.Length, out _));
		Assert.AreEqual(9, scanner.FindEnd(6, snippet.Length, out _));
	}

	[TestMethod]
	public void FindEnd_TheInnerConstructAskedFirst_GivesTheSameAnswersAsTheOuterAskedFirst()
	{
		const string snippet = "${1:${2:x}y}";

		var innerFirst = new SnippetConstructScanner(snippet);

		int inner = innerFirst.FindEnd(6, snippet.Length, out _);
		int outer = innerFirst.FindEnd(2, snippet.Length, out _);

		Assert.AreEqual(9, inner);
		Assert.AreEqual(11, outer);
	}

	[TestMethod]
	public void FindEnd_AnUnterminatedOuterConstructAroundAClosedOne_IsUnterminatedAndStillSawACloseBrace()
	{
		const string snippet = "${1:${2:x}";

		var scanner = new SnippetConstructScanner(snippet);

		Assert.AreEqual(-1, scanner.FindEnd(2, snippet.Length, out bool outerHasCloseBrace));
		Assert.IsTrue(outerHasCloseBrace);
		Assert.AreEqual(9, scanner.FindEnd(6, snippet.Length, out _));
	}

	[TestMethod]
	public void FindEnd_ARunOfOpensBeforeOneCloseBrace_LeavesEachButTheLastUnterminated()
	{
		const string snippet = "${${${}";

		var scanner = new SnippetConstructScanner(snippet);

		Assert.AreEqual(-1, scanner.FindEnd(2, snippet.Length, out bool firstHasCloseBrace));
		Assert.IsTrue(firstHasCloseBrace);
		Assert.AreEqual(-1, scanner.FindEnd(4, snippet.Length, out bool secondHasCloseBrace));
		Assert.IsTrue(secondHasCloseBrace);
		Assert.AreEqual(6, scanner.FindEnd(6, snippet.Length, out bool lastHasCloseBrace));
		Assert.IsTrue(lastHasCloseBrace);
	}

	[TestMethod]
	public void FindEnd_AConstructThatOpensAfterTheLastCloseBrace_ReportsNoCloseBraceInOnePassWithAnEarlierOne()
	{
		// One pass from the outer construct settles every construct on the way: the inner one closes, and the later one opens past the only close brace.
		const string snippet = "${${a}${b";

		var scanner = new SnippetConstructScanner(snippet);

		Assert.AreEqual(-1, scanner.FindEnd(2, snippet.Length, out bool outerHasCloseBrace));
		Assert.IsTrue(outerHasCloseBrace);
		Assert.AreEqual(5, scanner.FindEnd(4, snippet.Length, out _));
		Assert.AreEqual(-1, scanner.FindEnd(8, snippet.Length, out bool laterHasCloseBrace));
		Assert.IsFalse(laterHasCloseBrace);
	}

	[TestMethod]
	public void FindEnd_NoCloseBraceInTheRange_ReportsNone()
	{
		const string snippet = "${1:x";

		Assert.AreEqual(-1, new SnippetConstructScanner(snippet).FindEnd(2, snippet.Length, out bool hasCloseBrace));
		Assert.IsFalse(hasCloseBrace);
	}

	[TestMethod]
	public void FindEnd_AnEscapedCloseBrace_CountsAsABraceSeenButDoesNotClose()
	{
		const string snippet = @"${1:\}";

		Assert.AreEqual(-1, new SnippetConstructScanner(snippet).FindEnd(2, snippet.Length, out bool hasCloseBrace));
		Assert.IsTrue(hasCloseBrace);
	}

	[TestMethod]
	public void FindEnd_ATerminatedChoice_IsSkippedAsAUnitWhoseBracesDoNotClose()
	{
		const string snippet = "${1:${2|a}b|}}";
		Assert.AreEqual(13, new SnippetConstructScanner(snippet).FindEnd(2, snippet.Length, out _));
	}

	[TestMethod]
	public void FindEnd_AnUnterminatedChoice_IsNotAConstructAndConsumesNoBraces()
	{
		const string snippet = "${1:${2|a}b}c}";
		Assert.AreEqual(9, new SnippetConstructScanner(snippet).FindEnd(2, snippet.Length, out _));
	}

	[TestMethod]
	public void FindEnd_TheRangeEndsBeforeTheCloseBrace_ReportsTheConstructUnterminatedAndKeepsTheLongerRangeApart()
	{
		const string snippet = "${1:${2:x}y}";

		var scanner = new SnippetConstructScanner(snippet);

		Assert.AreEqual(-1, scanner.FindEnd(2, endIndex: 11, out bool hasCloseBrace));
		Assert.IsTrue(hasCloseBrace);
		Assert.AreEqual(9, scanner.FindEnd(6, endIndex: 11, out _));
		Assert.AreEqual(11, scanner.FindEnd(2, snippet.Length, out _));
	}

	[TestMethod]
	public void FindEnd_AnIndexZeroHeadAskedAbout_ClosesAtTheFirstUnownedCloseBrace()
	{
		const string snippet = "${0|a}";

		Assert.AreEqual(5, new SnippetConstructScanner(snippet).FindEnd(2, snippet.Length, out bool hasCloseBrace));
		Assert.IsTrue(hasCloseBrace);
	}

	[TestMethod]
	public void FindEnd_OpensInsideASkippedChoice_AreAnsweredInEveryAskOrder()
	{
		// The scan from the outer construct skips the terminated choice at 4 as a unit, so it never opens the constructs inside it.
		// The expansion reads the choice as an index zero construct and asks about the opens inside it all the same.
		const string snippet = "${1:${0|${x${y|}}";

		int[] bodies = [2, 6, 10, 13];
		int[] closes = [16, -1, 16, 15];

		var ascending = new SnippetConstructScanner(snippet);
		var descending = new SnippetConstructScanner(snippet);

		for (int i = 0; i < bodies.Length; i++)
		{
			Assert.AreEqual(closes[i], ascending.FindEnd(bodies[i], snippet.Length, out bool ascendingHasCloseBrace));
			Assert.IsTrue(ascendingHasCloseBrace);

			int last = bodies.Length - 1 - i;

			Assert.AreEqual(closes[last], descending.FindEnd(bodies[last], snippet.Length, out bool descendingHasCloseBrace));
			Assert.IsTrue(descendingHasCloseBrace);
		}
	}

	[TestMethod]
	[DataRow(@"${YEAR/\d{2}(\d{2})/$1/}")]
	[DataRow(@"${TM_FILENAME/[^}]+/X/}")]
	[DataRow(@"${1/(.*)/${1:/upcase}/}")]
	[DataRow(@"${V/(a)\/(b)/${1:/upcase}\/${2:+x}/gi}")]
	public void FindEnd_ATransform_ClosesAfterItsOptionsWhateverBracesItsRegexHolds(string snippet)
	{
		Assert.AreEqual(snippet.Length - 1, new SnippetConstructScanner(snippet).FindEnd(2, snippet.Length, out bool hasCloseBrace));
		Assert.IsTrue(hasCloseBrace);
	}

	[TestMethod]
	public void FindEnd_ATransformNestedInADefault_IsSkippedAsAUnit()
	{
		const string snippet = @"${1:${YEAR/\d{2}/x/}y}";

		var scanner = new SnippetConstructScanner(snippet);

		Assert.AreEqual(snippet.Length - 1, scanner.FindEnd(2, snippet.Length, out _));
		Assert.AreEqual(snippet.Length - 3, scanner.FindEnd(6, snippet.Length, out _));
	}

	[TestMethod]
	public void FindEnd_ATransformAskedBeforeItsEnclosingConstruct_GivesTheSameAnswers()
	{
		const string snippet = @"${1:${YEAR/\d{2}/x/}y}";

		var innerFirst = new SnippetConstructScanner(snippet);

		Assert.AreEqual(snippet.Length - 3, innerFirst.FindEnd(6, snippet.Length, out _));
		Assert.AreEqual(snippet.Length - 1, innerFirst.FindEnd(2, snippet.Length, out _));
	}

	[TestMethod]
	[DataRow("${V/a/b}")]
	[DataRow("${V/a}")]
	[DataRow("${V/a/b/ x}")]
	[DataRow("${1/a}")]
	public void FindEnd_ATransformThatLacksAPartOrHoldsBadOptions_ClosesAtTheFirstUnownedCloseBrace(string snippet) =>
		Assert.AreEqual(snippet.Length - 1, new SnippetConstructScanner(snippet).FindEnd(2, snippet.Length, out _));

	[TestMethod]
	public void FindEnd_ABodyThatNamesAVariableButNoSlash_IsNotATransform()
	{
		const string snippet = @"${V\/a\/b/}x}";
		Assert.AreEqual(snippet.Length - 3, new SnippetConstructScanner(snippet).FindEnd(2, snippet.Length, out _));
	}

	[TestMethod]
	[DataRow("${A/x/", "}")]
	[DataRow("${A/x/y/", "}")]
	[DataRow(@"\${A/", "}")]
	[DataRow("${A/", "/}")]
	public void FindEnd_EveryOpenOfALongRunOfTransformHeads_AnswersInLinearTime(string unit, string closers)
	{
		const int runLength = 20_000;

		string snippet = string.Concat(Enumerable.Repeat(unit, runLength)) + string.Concat(Enumerable.Repeat(closers, runLength));

		var scanner = new SnippetConstructScanner(snippet);
		var stopwatch = Stopwatch.StartNew();

		for (int open = 0; open < runLength; open++)
		{
			int bodyStart = (open * unit.Length) + unit.IndexOf('{') + 1;
			_ = scanner.FindEnd(bodyStart, snippet.Length, out _);
		}

		stopwatch.Stop();

		// Far above the cost of a linear pass, so a loaded machine does not fail it, and far below the cost of a scan per open.
		Assert.IsLessThan(TimeSpan.FromSeconds(5), stopwatch.Elapsed);
	}

	[TestMethod]
	public void FindEnd_EveryOpenOfALongRunOfChoiceLikeOpens_AnswersInLinearTime()
	{
		// Each open reads as the head of a choice that never terminates, so the scan from the first one never opens the others.
		const string unit = "${0|a";
		const int runLength = 40_000;

		string snippet = string.Concat(Enumerable.Repeat(unit, runLength)) + "}";

		var scanner = new SnippetConstructScanner(snippet);
		var stopwatch = Stopwatch.StartNew();

		for (int open = 0; open < runLength; open++)
			Assert.AreEqual(snippet.Length - 1, scanner.FindEnd(contentStartIndex: (open * unit.Length) + 2, snippet.Length, out _));

		stopwatch.Stop();

		// Far above the cost of a linear pass, so a loaded machine does not fail it, and far below the cost of a scan per open.
		Assert.IsLessThan(TimeSpan.FromSeconds(5), stopwatch.Elapsed);
	}
}
