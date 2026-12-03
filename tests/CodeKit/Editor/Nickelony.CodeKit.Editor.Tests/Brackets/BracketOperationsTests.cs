namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Verifies bracket pairing, nesting depth, unmatched brackets, string and comment skipping, and the caret lookups.
/// </summary>
[TestClass]
public sealed class BracketOperationsTests
{
	private static readonly CommentSyntax s_luaLike = new(
		"--",
		new BlockCommentSyntax("--[[", "]]", allowNesting: false),
		StringLiteralStyles.DoubleQuoted | StringLiteralStyles.SingleQuoted
	);

	private static string Describe(IReadOnlyList<BracketToken> tokens) =>
		string.Join(" ", tokens.Select(token => $"{token.Character}{token.Offset}@{token.Depth}>{token.PartnerOffset}"));

	[TestMethod]
	public void Scan_PairsNestedBracketsAndGivesDepths() =>
		Assert.AreEqual("(0@0>5 [1@1>2 ]2@1>1 {3@1>4 }4@1>3 )5@0>0", Describe(BracketOperations.Scan("([]{})", default)));

	[TestMethod]
	public void Scan_GivesSiblingsTheSameDepth()
	{
		IReadOnlyList<BracketToken> tokens = BracketOperations.Scan("(a)(b)", default);

		Assert.AreEqual(4, tokens.Count);
		Assert.IsTrue(tokens.All(token => token.Depth == 0));
	}

	[TestMethod]
	public void Scan_MarksAClosingBracketWithNoOpenerAsUnmatched()
	{
		IReadOnlyList<BracketToken> tokens = BracketOperations.Scan("a)b", default);

		Assert.AreEqual(1, tokens.Count);
		Assert.IsFalse(tokens[0].IsMatched);
		Assert.IsFalse(tokens[0].IsOpening);
	}

	[TestMethod]
	public void Scan_MarksAnOpeningBracketNothingClosesAsUnmatched()
	{
		IReadOnlyList<BracketToken> tokens = BracketOperations.Scan("(a[b]", default);

		Assert.IsFalse(tokens[0].IsMatched);
		Assert.IsTrue(tokens[1].IsMatched);
		Assert.AreEqual(1, tokens[1].Depth);
	}

	[TestMethod]
	public void Scan_ALateCloserLeavesTheBracketsAboveItUnmatched()
	{
		IReadOnlyList<BracketToken> tokens = BracketOperations.Scan("( [ )", default);

		Assert.IsTrue(tokens[0].IsMatched);
		Assert.IsFalse(tokens[1].IsMatched);
		Assert.AreEqual(0, tokens[2].PartnerOffset);
	}

	[TestMethod]
	public void Scan_AMismatchedCloserIsUnmatchedAndKeepsTheOpener()
	{
		IReadOnlyList<BracketToken> tokens = BracketOperations.Scan("(]", default);

		Assert.IsFalse(tokens[0].IsMatched);
		Assert.IsFalse(tokens[1].IsMatched);
	}

	[TestMethod]
	public void Scan_SkipsBracketsInStringsAndComments()
	{
		const string text = "f(\"(\") -- ( \n g('[') --[[ ) ]] h()";

		IReadOnlyList<BracketToken> tokens = BracketOperations.Scan(text, s_luaLike);

		Assert.AreEqual(6, tokens.Count);
		Assert.IsTrue(tokens.All(token => token.IsMatched));
	}

	[TestMethod]
	public void Scan_WithoutASyntax_CountsBracketsInStrings() => Assert.AreEqual(3, BracketOperations.Scan("(\"(\")", default).Count);

	[TestMethod]
	public void Scan_WithOtherPairs_FindsOnlyThose()
	{
		IReadOnlyList<BracketToken> tokens = BracketOperations.Scan("(<a>)", default, [new BracketPair('<', '>')]);
		Assert.AreEqual("<1@0>3 >3@0>1", Describe(tokens));
	}

	[TestMethod]
	public void Scan_WithPairsThatShareACharacter_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => BracketOperations.Scan("", default, [new BracketPair('(', ')'), new BracketPair('(', ']')]));
		Assert.ThrowsExactly<ArgumentException>(() => BracketOperations.Scan("", default, [new BracketPair('|', '|')]));
	}

	[TestMethod]
	public void Scan_WithoutPairs_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => BracketOperations.Scan("", default, null!));

	[TestMethod]
	public void Scan_OfEmptyText_FindsNothing() => Assert.AreEqual(0, BracketOperations.Scan("", default).Count);

	[TestMethod]
	public void FindFirstAtOrAfter_FindsTheIndexOfTheFirstBracketFromAnOffset()
	{
		IReadOnlyList<BracketToken> tokens = BracketOperations.Scan("a(b)c(d)", default);

		Assert.AreEqual(0, BracketOperations.FindFirstAtOrAfter(tokens, 0));
		Assert.AreEqual(0, BracketOperations.FindFirstAtOrAfter(tokens, 1));
		Assert.AreEqual(1, BracketOperations.FindFirstAtOrAfter(tokens, 2));
		Assert.AreEqual(2, BracketOperations.FindFirstAtOrAfter(tokens, 4));
		Assert.AreEqual(4, BracketOperations.FindFirstAtOrAfter(tokens, 99));
	}

	[TestMethod]
	public void FindAtCaret_PrefersTheBracketAfterTheCaret()
	{
		IReadOnlyList<BracketToken> tokens = BracketOperations.Scan("(())", default);

		Assert.AreEqual(1, BracketOperations.FindAtCaret(tokens, 1)!.Value.Offset);
		Assert.AreEqual(0, BracketOperations.FindAtCaret(tokens, 0)!.Value.Offset);
		Assert.AreEqual(3, BracketOperations.FindAtCaret(tokens, 4)!.Value.Offset);
	}

	[TestMethod]
	public void FindAtCaret_FallsBackToTheBracketBeforeTheCaret()
	{
		IReadOnlyList<BracketToken> tokens = BracketOperations.Scan("(a)", default);

		Assert.AreEqual(2, BracketOperations.FindAtCaret(tokens, 3)!.Value.Offset);
		Assert.AreEqual(0, BracketOperations.FindAtCaret(tokens, 1)!.Value.Offset);
	}

	[TestMethod]
	public void FindAtCaret_AnUnmatchedBracketAfterTheCaret_GivesWayToAMatchedOneBeforeIt()
	{
		IReadOnlyList<BracketToken> tokens = BracketOperations.Scan("(a)}", default);

		Assert.AreEqual(2, BracketOperations.FindAtCaret(tokens, 3)!.Value.Offset);

		// With nothing matched on either side, the bracket after the caret still wins.
		IReadOnlyList<BracketToken> unmatched = BracketOperations.Scan("{)", default);

		Assert.AreEqual(1, BracketOperations.FindAtCaret(unmatched, 1)!.Value.Offset);
	}

	[TestMethod]
	public void FindAtCaret_ReturnsNullWhenTheCaretTouchesNoBracket()
	{
		IReadOnlyList<BracketToken> tokens = BracketOperations.Scan("(ab)", default);

		Assert.IsNull(BracketOperations.FindAtCaret(tokens, 2));
		Assert.IsNull(BracketOperations.FindAtCaret([], 0));
	}

	[TestMethod]
	public void NullTokens_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => BracketOperations.FindFirstAtOrAfter(null!, 0));
		Assert.ThrowsExactly<ArgumentNullException>(() => BracketOperations.FindAtCaret(null!, 0));
	}

	[TestMethod]
	public void StandardPairs_AreThreeKindsOfBracket()
	{
		Assert.HasCount(3, BracketOperations.StandardPairs);
		Assert.AreEqual(new BracketPair('(', ')'), BracketPair.Parentheses);
		Assert.AreEqual(new BracketPair('[', ']'), BracketPair.SquareBrackets);
		Assert.AreEqual(new BracketPair('{', '}'), BracketPair.Braces);
	}
}
