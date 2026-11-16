using Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Every case carries the tokens "alpha" at [0, 5), "beta" at [10, 14) and "gamma" at [20, 25) of a 30-character text.
/// </summary>
[TestClass]
public sealed class SemanticTokenCarryTests
{
	private const int MaxChanges = 200;

	private static readonly SemanticToken[] s_tokens = [Token(0, 5, "alpha"), Token(10, 4, "beta"), Token(20, 5, "gamma")];

	[TestMethod]
	public void TryCarry_NoChangeSince_ReturnsTheSameTokens()
	{
		var tracker = new ChangeTracker();

		Assert.IsTrue(
			SemanticTokenMapper.TryCarry(
				tokens: s_tokens,
				version: tracker.Version,
				changes: tracker,
				textLength: 30,
				MaxChanges,
				out IReadOnlyList<SemanticToken> carried
			)
		);

		Assert.AreSame(s_tokens, carried);
	}

	[TestMethod]
	public void TryCarry_InsertionBeforeTheTokens_MovesThemAll()
	{
		var tracker = new ChangeTracker();
		long version = tracker.Version;

		tracker.Record(TextChange.FromInsertedText(offset: 0, removedLength: 0, insertedText: "x = "));

		IReadOnlyList<SemanticToken> carried = Carry(tracker, version, textLength: 34);

		Assert.HasCount(3, carried);
		Assert.AreEqual(new TextRange(4, 5), carried[0].Range);
		Assert.AreEqual(new TextRange(14, 4), carried[1].Range);
		Assert.AreEqual(new TextRange(24, 5), carried[2].Range);
		Assert.AreEqual("beta", carried[1].Type);
	}

	[TestMethod]
	public void TryCarry_InsertionBetweenTheTokens_MovesOnlyTheTokensAfterIt()
	{
		var tracker = new ChangeTracker();
		long version = tracker.Version;

		tracker.Record(TextChange.FromInsertedText(offset: 15, removedLength: 0, insertedText: "\n\n"));

		IReadOnlyList<SemanticToken> carried = Carry(tracker, version, textLength: 32);

		Assert.AreEqual(new TextRange(0, 5), carried[0].Range);
		Assert.AreEqual(new TextRange(10, 4), carried[1].Range);
		Assert.AreEqual(new TextRange(22, 5), carried[2].Range);
	}

	[TestMethod]
	public void TryCarry_WordCharactersTypedInsideAToken_ExtendThatTokenAndMoveTheNextOnes()
	{
		var tracker = new ChangeTracker();
		long version = tracker.Version;

		tracker.Record(TextChange.FromInsertedText(offset: 12, removedLength: 0, insertedText: "ta"));

		IReadOnlyList<SemanticToken> carried = Carry(tracker, version, textLength: 32);

		Assert.AreEqual(new TextRange(0, 5), carried[0].Range);
		Assert.AreEqual(new TextRange(10, 6), carried[1].Range);
		Assert.AreEqual(new TextRange(22, 5), carried[2].Range);
	}

	[TestMethod]
	public void TryCarry_PunctuationTypedInsideAToken_DropsThatToken()
	{
		var tracker = new ChangeTracker();
		long version = tracker.Version;

		tracker.Record(TextChange.FromInsertedText(offset: 12, removedLength: 0, insertedText: "."));

		IReadOnlyList<SemanticToken> carried = Carry(tracker, version, textLength: 31);

		Assert.HasCount(2, carried);
		Assert.AreEqual("alpha", carried[0].Type);
		Assert.AreEqual("gamma", carried[1].Type);
		Assert.AreEqual(new TextRange(21, 5), carried[1].Range);
	}

	[TestMethod]
	public void TryCarry_DeletionBeforeInsideAndAfterTokens_MovesAndShrinksThem()
	{
		var tracker = new ChangeTracker();
		long version = tracker.Version;

		// Each change addresses the text as the ones before it left it: the first removes "ph" inside "alpha", the second removes the
		// two characters before "beta", and the third removes the last character of the text.
		tracker.Record(new TextChange(Offset: 2, RemovedLength: 2, InsertedLength: 0));
		tracker.Record(new TextChange(Offset: 6, RemovedLength: 2, InsertedLength: 0));
		tracker.Record(new TextChange(Offset: 25, RemovedLength: 1, InsertedLength: 0));

		IReadOnlyList<SemanticToken> carried = Carry(tracker, version, textLength: 25);

		Assert.HasCount(3, carried);
		Assert.AreEqual(new TextRange(0, 3), carried[0].Range);
		Assert.AreEqual(new TextRange(6, 4), carried[1].Range);
		Assert.AreEqual(new TextRange(16, 5), carried[2].Range);
	}

	[TestMethod]
	public void TryCarry_ChangeThatCrossesATokenBoundary_DropsThatTokenOnly()
	{
		var tracker = new ChangeTracker();
		long version = tracker.Version;

		// Removing [12, 22) crosses the end of "beta" and the start of "gamma".
		tracker.Record(new TextChange(Offset: 12, RemovedLength: 10, InsertedLength: 0));

		IReadOnlyList<SemanticToken> carried = Carry(tracker, version, textLength: 20);

		Assert.AreEqual("alpha", carried.Single().Type);
	}

	[TestMethod]
	public void TryCarry_TokenThatReachesPastTheEarlierText_IsClippedBeforeTheChangesApply()
	{
		var tracker = new ChangeTracker();
		long version = tracker.Version;

		tracker.Record(new TextChange(Offset: 0, RemovedLength: 3, InsertedLength: 0));

		// The text had 15 characters, so the token that reached to 20 ends at 15, and the removal moves it back by 3.
		Assert.IsTrue(
			SemanticTokenMapper.TryCarry(
				tokens: [Token(10, 10, "long")],
				version,
				changes: tracker,
				textLength: 12,
				MaxChanges,
				out IReadOnlyList<SemanticToken> carried
			)
		);

		Assert.AreEqual(new TextRange(7, 5), carried.Single().Range);
	}

	[TestMethod]
	public void TryCarry_MoreChangesThanTheBound_CarriesNothing()
	{
		var tracker = new ChangeTracker();
		long version = tracker.Version;

		for (int index = 0; index < 4; index++)
			tracker.Record(new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: 1));

		Assert.IsFalse(
			SemanticTokenMapper.TryCarry(
				tokens: s_tokens,
				version,
				changes: tracker,
				textLength: 34,
				maxChanges: 3,
				out IReadOnlyList<SemanticToken> carried
			)
		);

		Assert.IsEmpty(carried);
		Assert.IsTrue(SemanticTokenMapper.TryCarry(tokens: s_tokens, version, changes: tracker, textLength: 34, maxChanges: 4, out carried));
	}

	[TestMethod]
	public void TryCarry_VersionTheTrackerDiscardedOrAheadOfIt_CarriesNothing()
	{
		var tracker = new ChangeTracker();
		long version = tracker.Version;

		tracker.Record(new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: 1));
		tracker.Record(new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: 1));

		Assert.IsFalse(
			SemanticTokenMapper.TryCarry(tokens: s_tokens, version: tracker.Version + 1, changes: tracker, textLength: 32, MaxChanges, carried: out _)
		);

		tracker.Discard(tracker.Version);

		Assert.IsFalse(SemanticTokenMapper.TryCarry(tokens: s_tokens, version, changes: tracker, textLength: 32, MaxChanges, carried: out _));
	}

	[TestMethod]
	public void TryCarry_TextTheTrackerResetSince_CarriesNothing()
	{
		var tracker = new ChangeTracker();
		long version = tracker.Version;

		tracker.Reset();

		Assert.IsFalse(SemanticTokenMapper.TryCarry(tokens: s_tokens, version, changes: tracker, textLength: 30, MaxChanges, carried: out _));
	}

	[TestMethod]
	public void TryCarry_ChangesThatDisagreeWithTheLengthOfTheText_CarryNothing()
	{
		var tracker = new ChangeTracker();
		long version = tracker.Version;

		tracker.Record(new TextChange(Offset: 0, RemovedLength: 0, InsertedLength: 50));

		// The text now would be shorter than the insertion alone, so the version cannot be the one the tokens describe.
		Assert.IsFalse(SemanticTokenMapper.TryCarry(tokens: s_tokens, version, changes: tracker, textLength: 10, MaxChanges, carried: out _));
	}

	[TestMethod]
	public void TryCarry_InvalidArguments_Throw()
	{
		var tracker = new ChangeTracker();

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SemanticTokenMapper.TryCarry(tokens: null!, version: 0, changes: tracker, textLength: 0, MaxChanges, carried: out _)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SemanticTokenMapper.TryCarry(tokens: s_tokens, version: 0, changes: null!, textLength: 0, MaxChanges, carried: out _)
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			SemanticTokenMapper.TryCarry(tokens: s_tokens, version: 0, changes: tracker, textLength: -1, MaxChanges, carried: out _)
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			SemanticTokenMapper.TryCarry(tokens: s_tokens, version: 0, changes: tracker, textLength: 0, maxChanges: -1, carried: out _)
		);
	}

	private static IReadOnlyList<SemanticToken> Carry(ChangeTracker tracker, long version, int textLength)
	{
		Assert.IsTrue(
			SemanticTokenMapper.TryCarry(
				tokens: s_tokens,
				version,
				changes: tracker,
				textLength,
				MaxChanges,
				out IReadOnlyList<SemanticToken> carried
			)
		);

		return carried;
	}

	private static SemanticToken Token(int offset, int length, string type) => new(new TextRange(offset, length), type);
}
