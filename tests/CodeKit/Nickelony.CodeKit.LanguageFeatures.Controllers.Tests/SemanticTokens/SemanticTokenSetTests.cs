using Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class SemanticTokenSetTests
{
	[TestMethod]
	public void Constructor_SkipsTokensThatCoverNoCharacterOfTheText_AndClipsTheOnesThatReachPastIt()
	{
		var set = new SemanticTokenSet([Token(10_000, 5), Token(15, 0), Token(3, 0), Token(12, 10), Token(0, 5)], textLength: 15);

		Assert.AreEqual(2, set.Count);
		Assert.AreEqual(new TextRange(0, 5), set.GetRange(0));
		Assert.AreEqual(new TextRange(12, 3), set.GetRange(1));
	}

	[TestMethod]
	public void Constructor_KeepsTheSpansInAscendingStartOrder_WhateverTheOrderOfTheTokens()
	{
		var set = new SemanticTokenSet([Token(8, 2), Token(0, 2), Token(4, 2)], textLength: 20);

		Assert.AreEqual(3, set.Count);
		Assert.AreEqual(0, set.GetRange(0).Offset);
		Assert.AreEqual(4, set.GetRange(1).Offset);
		Assert.AreEqual(8, set.GetRange(2).Offset);
	}

	[TestMethod]
	public void Apply_MovesAndShrinksTheSpansAndDropsTheOnesAChangeCrosses()
	{
		var set = new SemanticTokenSet([Token(0, 5), Token(10, 5), Token(20, 5)], textLength: 30);

		// Removing [12, 22) crosses the end of the second span and the start of the third.
		set.Apply(new TextChange(Offset: 12, RemovedLength: 10, InsertedLength: 0));

		Assert.AreEqual(1, set.Count);
		Assert.AreEqual(new TextRange(0, 5), set.GetRange(0));

		set.Apply(new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: 3));

		Assert.AreEqual(new TextRange(3, 5), set.GetRange(0));
	}

	[TestMethod]
	public void Apply_ChangesInOrder_EachAddressTheTextTheOnesBeforeItLeft()
	{
		var set = new SemanticTokenSet([Token(10, 5)], textLength: 30);

		set.Apply(new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: 4));
		set.Apply(new TextChange(Offset: 14, RemovedLength: 2, InsertedLength: 0));

		Assert.AreEqual(1, set.Count);
		Assert.AreEqual(new TextRange(14, 3), set.GetRange(0));
	}

	[TestMethod]
	public void CollectOverlapping_ReturnsTheTokensThatShareACharacterWithTheRange_InPaintOrder()
	{
		var set = new SemanticTokenSet(
			[Token(4, 2, "later"), Token(0, 3), Token(4, 4, "longer"), Token(4, 2, "last-of-equal"), Token(20, 2)],
			textLength: 30
		);

		List<int> indexes = [];

		set.CollectOverlapping(new TextRange(2, 6), indexes);

		// The token at [0, 3) starts first; of the three that start at 4, the two of length 2 paint in push order and the longer one over them.
		Assert.HasCount(4, indexes);
		Assert.AreEqual(SemanticTokenTypes.Variable, set.GetToken(indexes[0]).Type);
		Assert.AreEqual("later", set.GetToken(indexes[1]).Type);
		Assert.AreEqual("last-of-equal", set.GetToken(indexes[2]).Type);
		Assert.AreEqual("longer", set.GetToken(indexes[3]).Type);
	}

	[TestMethod]
	public void CollectOverlapping_ATokenThatSpansSeveralLines_IsFoundOnEachOfThem()
	{
		// The lines of "ab\ncd\nef" are [0, 2), [3, 5) and [6, 8); the first token covers every one of them.
		var set = new SemanticTokenSet([Token(1, 6), Token(3, 1)], textLength: 8);

		List<int> indexes = [];

		set.CollectOverlapping(new TextRange(0, 2), indexes);
		Assert.HasCount(1, indexes);

		set.CollectOverlapping(new TextRange(3, 2), indexes);
		Assert.HasCount(2, indexes);

		set.CollectOverlapping(new TextRange(6, 2), indexes);

		Assert.HasCount(1, indexes);
		Assert.AreEqual(new TextRange(1, 6), set.GetRange(indexes[0]));
	}

	[TestMethod]
	public void CollectOverlapping_ATokenThatEndsAtTheStartOfTheRange_IsNotFound()
	{
		var set = new SemanticTokenSet([Token(0, 3), Token(6, 2)], textLength: 10);

		List<int> indexes = [];

		set.CollectOverlapping(new TextRange(3, 3), indexes);

		Assert.IsEmpty(indexes);
	}

	[TestMethod]
	public void FindChangedRanges_EqualSets_FindNothing()
	{
		var shown = new SemanticTokenSet([Token(0, 5), Token(10, 5, "other")], textLength: 30);
		var pushed = new SemanticTokenSet([Token(0, 5), Token(10, 5, "other")], textLength: 30);

		Assert.IsEmpty(pushed.FindChangedRanges(shown));
	}

	[TestMethod]
	public void FindChangedRanges_ATokenThatDiffersInOneSpot_FindsThatSpotOnly()
	{
		var shown = new SemanticTokenSet([Token(0, 5), Token(10, 5), Token(20, 5)], textLength: 30);
		var pushed = new SemanticTokenSet([Token(0, 5), Token(10, 5, "other"), Token(20, 5)], textLength: 30);

		Assert.AreEqual(new TextRange(10, 5), pushed.FindChangedRanges(shown).Single());
	}

	[TestMethod]
	public void FindChangedRanges_AnAddedAndARemovedToken_FindBothSpans()
	{
		var shown = new SemanticTokenSet([Token(0, 5), Token(10, 5)], textLength: 30);
		var pushed = new SemanticTokenSet([Token(0, 5), Token(20, 5)], textLength: 30);

		IReadOnlyList<TextRange> changed = pushed.FindChangedRanges(shown);

		Assert.HasCount(2, changed);
		Assert.AreEqual(new TextRange(10, 5), changed[0]);
		Assert.AreEqual(new TextRange(20, 5), changed[1]);
	}

	[TestMethod]
	public void FindChangedRanges_TokensThatTouchOrOverlap_MergeIntoOneRange()
	{
		var shown = new SemanticTokenSet([], textLength: 30);
		var pushed = new SemanticTokenSet([Token(2, 3), Token(5, 3), Token(7, 4)], textLength: 30);

		Assert.AreEqual(new TextRange(2, 9), pushed.FindChangedRanges(shown).Single());
	}

	[TestMethod]
	public void FindChangedRanges_AgainstNothing_FindsEveryToken()
	{
		var pushed = new SemanticTokenSet([Token(0, 2), Token(5, 2)], textLength: 30);
		Assert.HasCount(2, pushed.FindChangedRanges(previous: null));
	}

	[TestMethod]
	public void FindChangedRanges_SpansTheEditsDropped_AreFoundWhenThePushHasTokensThere()
	{
		var shown = new SemanticTokenSet([Token(0, 5), Token(10, 5)], textLength: 30);

		// Removing [3, 13) crosses both spans and shrinks the text to 20 characters, so none is shown; the push describes the text with two tokens.
		shown.Apply(new TextChange(Offset: 3, RemovedLength: 10, InsertedLength: 0));

		var pushed = new SemanticTokenSet([Token(0, 2), Token(5, 2)], textLength: 20);

		IReadOnlyList<TextRange> changed = pushed.FindChangedRanges(shown);

		Assert.HasCount(2, changed);
		Assert.AreEqual(new TextRange(0, 2), changed[0]);
		Assert.AreEqual(new TextRange(5, 2), changed[1]);
	}

	[TestMethod]
	public void FindChangedRanges_MoreRangesThanTheBound_ReportsTheOneRangeThatSpansThem()
	{
		var tokens = new List<SemanticToken>();

		for (int index = 0; index < 300; index++)
			tokens.Add(Token(index * 4, 2));

		var pushed = new SemanticTokenSet(tokens, textLength: 2_000);

		Assert.AreEqual(new TextRange(0, (299 * 4) + 2), pushed.FindChangedRanges(previous: null).Single());
	}

	[TestMethod]
	public void Constructor_InvalidArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new SemanticTokenSet(null!, textLength: 5));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SemanticTokenSet([], textLength: -1));
	}

	[TestMethod]
	public void GetRange_AndGetToken_OutsideTheSpans_Throw()
	{
		var set = new SemanticTokenSet([Token(0, 2)], textLength: 5);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => set.GetRange(1));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => set.GetToken(-1));
	}

	private static SemanticToken Token(int offset, int length, string type = SemanticTokenTypes.Variable) => new(new TextRange(offset, length), type);
}
