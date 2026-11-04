using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class LoggedServerTextTests
{
	[TestMethod]
	public void Cut_TextThatFitsTheBound_IsReturnedUnchanged()
	{
		string atTheBound = new('x', LoggedServerText.MaxLoggedTextCharacters);

		Assert.AreSame(atTheBound, LoggedServerText.Cut(atTheBound));
		Assert.AreEqual(string.Empty, LoggedServerText.Cut(string.Empty));
	}

	[TestMethod]
	public void Cut_TextPastTheBound_KeepsTheBoundAndStatesTheLength()
	{
		string text = new string('x', LoggedServerText.MaxLoggedTextCharacters) + "tail";

		string cut = LoggedServerText.Cut(text);

		Assert.AreEqual(new string('x', LoggedServerText.MaxLoggedTextCharacters) + $" [cut: {text.Length} characters]", cut);
	}

	[TestMethod]
	public void Cut_BetweenTheHalvesOfASurrogatePair_KeepsNeitherHalf()
	{
		string text = new string('x', LoggedServerText.MaxLoggedTextCharacters - 1) + "\U0001F600tail";

		string cut = LoggedServerText.Cut(text);

		Assert.StartsWith(new string('x', LoggedServerText.MaxLoggedTextCharacters - 1) + " [cut: ", cut);
		Assert.DoesNotContain('\uD83D', cut);
	}
}
