namespace Nickelony.CodeKit.Text.Tests;

[TestClass]
public sealed class TextTruncatorTests
{
	[TestMethod]
	public void Truncate_TextThatFitsTheBound_IsReturnedUnchanged()
	{
		string atTheBound = new('x', 5);
		Assert.AreSame(atTheBound, TextTruncator.Truncate(atTheBound, maxCharacters: 5));

		Assert.AreEqual(string.Empty, TextTruncator.Truncate(string.Empty, maxCharacters: 5));
	}

	[TestMethod]
	public void Truncate_TextPastTheBound_KeepsTheBoundAndStatesTheLength() =>
		Assert.AreEqual("abcde [cut: 12 characters]", TextTruncator.Truncate("abcdefghijkl", maxCharacters: 5));

	[TestMethod]
	public void Truncate_BetweenTheHalvesOfASurrogatePair_KeepsNeitherHalf() =>
		Assert.AreEqual("ab [cut: 6 characters]", TextTruncator.Truncate("ab\U0001F600cd", maxCharacters: 3));

	[TestMethod]
	public void Truncate_AfterACompleteSurrogatePair_KeepsTheWholePair() =>
		Assert.AreEqual("a\U0001F600 [cut: 5 characters]", TextTruncator.Truncate("a\U0001F600cd", maxCharacters: 3));

	[TestMethod]
	public void Truncate_WithNoBound_ReturnsTheTextAsGiven()
	{
		string longText = new('x', 500_000);
		Assert.AreSame(longText, TextTruncator.Truncate(longText, maxCharacters: null));
	}

	[TestMethod]
	public void Truncate_WithNoText_ReturnsNull()
	{
		Assert.IsNull(TextTruncator.Truncate(text: null, maxCharacters: 5));
		Assert.IsNull(TextTruncator.Truncate(text: null, maxCharacters: null));
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	public void Truncate_WithABoundThatIsNotPositive_Throws(int maxCharacters)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextTruncator.Truncate("abc", maxCharacters));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextTruncator.Truncate(text: null, maxCharacters));
	}

	[TestMethod]
	public void DefaultMaxLoggedCharacters_IsPositive() => Assert.IsGreaterThan(0, TextTruncator.DefaultMaxLoggedCharacters);
}
