namespace Nickelony.CodeKit.Text.Tests;

/// <summary>
/// Verifies the nearest-token lookup of <see cref="IdentifierRangeMode.Nearest"/>: touching tokens, distances,
/// ties and line limits.
/// </summary>
[TestClass]
public sealed class IdentifierOperationsNearestTests
{
	// Digits may continue a token but not start one.
	private static readonly IdentifierCharacterPolicy s_continuationPolicy = IdentifierCharacterPolicy.Create(
		static c => char.IsLetterOrDigit(c) || c == '_',
		static c => char.IsLetter(c) || c == '_'
	);

	private static string? Find(string text, int offset, IdentifierCharacterPolicy? policy = null)
	{
		TextRange? range = IdentifierOperations.FindTokenRange(
			snapshot: new StringTextSnapshot(text),
			offset,
			policy: policy ?? IdentifierCharacterPolicy.Default,
			mode: IdentifierRangeMode.Nearest
		);

		return range is { } found ? text.Substring(found.Offset, found.Length) : null;
	}

	[TestMethod]
	public void Nearest_AnOffsetInsideATokenTakesThatToken() => Assert.AreEqual("alpha", Find("alpha beta", 2));

	[TestMethod]
	public void Nearest_AnOffsetAtTheEndOfATokenTakesThatToken() => Assert.AreEqual("alpha", Find("alpha beta", 5));

	[TestMethod]
	public void Nearest_AnOffsetThatTouchesNoTokenTakesTheCloserOne()
	{
		Assert.AreEqual("alpha", Find("alpha  (  beta", 6));
		Assert.AreEqual("beta", Find("alpha  (  beta", 9));
	}

	[TestMethod]
	public void Nearest_ATieTakesTheTokenBeforeTheOffset() => Assert.AreEqual("alpha", Find("alpha  beta", 6));

	[TestMethod]
	public void Nearest_AnOffsetBeforeTheFirstTokenTakesIt() => Assert.AreEqual("alpha", Find("   alpha", 0));

	[TestMethod]
	public void Nearest_AnOffsetAfterTheLastTokenTakesIt() => Assert.AreEqual("alpha", Find("alpha   ", 8));

	[TestMethod]
	public void Nearest_LooksAlongTheLineOfTheOffsetOnly()
	{
		Assert.IsNull(Find("alpha\n   \nbeta", 7));
		Assert.AreEqual("beta", Find("alpha\n  beta", 8));
	}

	[TestMethod]
	public void Nearest_SkipsATokenThatDoesNotStartWithAStartCharacter()
	{
		// Digits continue a token but do not start one, so the run of digits is no token.
		Assert.AreEqual("beta", Find("123    beta", 4, s_continuationPolicy));
		Assert.IsNull(Find("123 (", 4, s_continuationPolicy));
	}

	[TestMethod]
	public void Nearest_APrecedingTokenWithoutAStartCharacterAllowsTheFollowingToken() =>
		Assert.AreEqual("beta", Find("1a (  beta", 3, s_continuationPolicy));

	[TestMethod]
	public void Nearest_InEmptyText_FindsNothing() => Assert.IsNull(Find("", 0));

	[TestMethod]
	public void Nearest_AnOffsetOutsideTheTextIsClamped() => Assert.AreEqual("beta", Find("alpha beta", 99));

	[TestMethod]
	public void Nearest_OnALineWithNoToken_FindsNothing() => Assert.IsNull(Find("alpha\n ( ) \nbeta", 8));
}
