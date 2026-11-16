namespace Nickelony.Toolkit.Localization.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(LocalizationProblemKind.MissingKey, 1)]
	[DataRow(LocalizationProblemKind.MissingFile, 2)]
	[DataRow(LocalizationProblemKind.BrokenFile, 3)]
	[DataRow(LocalizationProblemKind.BadPlaceholder, 4)]
	[DataRow(LocalizationProblemKind.MissingLanguage, 5)]
	public void LocalizationProblemKind_Member_KeepsItsValue(LocalizationProblemKind kind, int value) => Assert.AreEqual(value, (int)kind);

	[TestMethod]
	public void LocalizationProblemKind_HasNoMemberBeyondThePinnedOnes() => Assert.AreEqual(5, Enum.GetValues<LocalizationProblemKind>().Length);
}
