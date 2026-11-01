namespace Nickelony.CodeKit.Text.Tests;

[TestClass]
public sealed class WhitespaceScanTests
{
	[TestMethod]
	[DataRow(' ', DisplayName = "Space")]
	[DataRow('\t', DisplayName = "Tab")]
	public void IsSpaceOrTab_SpaceAndTab_ReturnsTrue(char character) => Assert.IsTrue(WhitespaceScan.IsSpaceOrTab(character));

	[TestMethod]
	[DataRow('\n', DisplayName = "LineFeed")]
	[DataRow('\r', DisplayName = "CarriageReturn")]
	[DataRow('\v', DisplayName = "VerticalTab")]
	[DataRow('\f', DisplayName = "FormFeed")]
	[DataRow('\u00A0', DisplayName = "NoBreakSpace")]
	[DataRow('\u2003', DisplayName = "EmSpace")]
	[DataRow('\u3000', DisplayName = "IdeographicSpace")]
	[DataRow('a', DisplayName = "Letter")]
	[DataRow('\0', DisplayName = "Nul")]
	public void IsSpaceOrTab_AnyOtherCharacter_ReturnsFalse(char character) => Assert.IsFalse(WhitespaceScan.IsSpaceOrTab(character));

	[TestMethod]
	public void IsSpaceOrTab_UnicodeWhitespace_IsNarrowerThanCharIsWhiteSpace() =>
		Assert.IsTrue(char.IsWhiteSpace('\u00A0') && !WhitespaceScan.IsSpaceOrTab('\u00A0'));
}
