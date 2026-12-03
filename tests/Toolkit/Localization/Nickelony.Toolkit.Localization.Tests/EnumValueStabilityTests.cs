namespace Nickelony.Toolkit.Localization.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(LocalizationIssueKind.MissingKey, 1)]
	[DataRow(LocalizationIssueKind.MissingFile, 2)]
	[DataRow(LocalizationIssueKind.InvalidFile, 3)]
	[DataRow(LocalizationIssueKind.InvalidPlaceholder, 4)]
	[DataRow(LocalizationIssueKind.MissingLanguage, 5)]
	[DataRow(LocalizationIssueKind.MissingPluralRule, 6)]
	[DataRow(LocalizationIssueKind.UnsupportedMarker, 7)]
	public void LocalizationIssueKind_Member_KeepsItsValue(LocalizationIssueKind kind, int value) => Assert.AreEqual(value, (int)kind);

	[TestMethod]
	public void LocalizationIssueKind_HasNoMemberBeyondThePinnedOnes() => Assert.AreEqual(7, Enum.GetValues<LocalizationIssueKind>().Length);
}
