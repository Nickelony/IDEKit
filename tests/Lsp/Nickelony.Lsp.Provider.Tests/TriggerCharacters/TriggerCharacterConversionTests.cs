namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class TriggerCharacterConversionTests
{
	[TestMethod]
	public void ToCharacters_KeepsTheEntriesOfOneCharacterInListOrder()
		=> Assert.AreSequenceEqual(['.', ':', '<'], TriggerCharacterConversion.ToCharacters([".", ":", "<"]));

	[TestMethod]
	public void ToCharacters_LeavesOutEntriesThatAreEmptyOrLongerThanOneCharacter()
		=> Assert.AreSequenceEqual(['(', ','], TriggerCharacterConversion.ToCharacters(["(", "->", "", "::", ","]));

	[TestMethod]
	public void ToCharacters_LeavesOutANullEntry()
		=> Assert.AreSequenceEqual(['('], TriggerCharacterConversion.ToCharacters(["(", null!]));

	[TestMethod]
	public void ToCharacters_KeepsAWhitespaceEntry()
		=> Assert.AreSequenceEqual([' ', '\n'], TriggerCharacterConversion.ToCharacters([" ", "\n"]));

	[TestMethod]
	public void ToCharacters_WithoutEntries_IsEmpty() => Assert.IsEmpty(TriggerCharacterConversion.ToCharacters([]));

	[TestMethod]
	public void Lists_AnEntryOfThatCharacter_IsTrue() => Assert.IsTrue(TriggerCharacterConversion.Lists([".", "("], '('));

	[TestMethod]
	public void Lists_AnEntryThatOnlyStartsWithTheCharacter_IsFalse() => Assert.IsFalse(TriggerCharacterConversion.Lists(["->"], '-'));

	[TestMethod]
	public void Lists_ACharacterNoEntryHas_IsFalse() => Assert.IsFalse(TriggerCharacterConversion.Lists([".", "("], ')'));

	[TestMethod]
	public void Lists_ComparesTheCaseOfTheCharacter() => Assert.IsFalse(TriggerCharacterConversion.Lists(["a"], 'A'));

	[TestMethod]
	public void Lists_ANullOrEmptyEntry_NeverMatches()
	{
		Assert.IsFalse(TriggerCharacterConversion.Lists([null!, ""], 'a'));
		Assert.IsFalse(TriggerCharacterConversion.Lists([""], '\0'));
	}
}
