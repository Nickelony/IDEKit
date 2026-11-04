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
}
