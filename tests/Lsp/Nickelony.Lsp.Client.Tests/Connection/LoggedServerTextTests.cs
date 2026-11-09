namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class LoggedServerTextTests
{
	[TestMethod]
	public void Cut_TextThatFitsTheBound_IsReturnedUnchanged()
	{
		Assert.AreEqual("abcde", LoggedServerText.Cut("abcde", maximum: 5));
		Assert.AreEqual(string.Empty, LoggedServerText.Cut(string.Empty, maximum: 5));
	}

	[TestMethod]
	public void Cut_TextPastTheBound_KeepsTheBoundAndStatesTheLengths()
	{
		string cut = LoggedServerText.Cut("abcdefghijkl", maximum: 5)!;

		Assert.StartsWith("abcde [cut: 12 characters, ", cut);
		Assert.Contains(nameof(LanguageServerOutputOptions.MaxLoggedTextCharacters) + " is 5]", cut);
		Assert.DoesNotContain("abcdef", cut);
	}

	[TestMethod]
	public void Cut_BetweenTheHalvesOfASurrogatePair_KeepsNeitherHalf()
	{
		string text = "ab\U0001F600cd";

		string cut = LoggedServerText.Cut(text, maximum: 3)!;

		Assert.StartsWith("ab [cut: ", cut);
		Assert.DoesNotContain('\uD83D', cut);
	}

	[TestMethod]
	public void Cut_WithNoBoundOrNoText_ReturnsTheTextAsGiven()
	{
		string longText = new('x', 500_000);

		Assert.AreSame(longText, LoggedServerText.Cut(longText, maximum: null));
		Assert.IsNull(LoggedServerText.Cut(text: null, maximum: 5));
	}
}
