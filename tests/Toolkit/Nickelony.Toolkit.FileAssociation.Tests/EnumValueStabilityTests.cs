namespace Nickelony.Toolkit.FileAssociation.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(FileAssociationOutcome.Unknown, 0)]
	[DataRow(FileAssociationOutcome.Applied, 1)]
	[DataRow(FileAssociationOutcome.Unchanged, 2)]
	[DataRow(FileAssociationOutcome.DeclaredAtBuildTime, 3)]
	[DataRow(FileAssociationOutcome.Unsupported, 4)]
	[DataRow(FileAssociationOutcome.Failed, 5)]
	[DataRow(FileAssociationOutcome.OverriddenByUserChoice, 6)]
	public void FileAssociationOutcome_Member_KeepsItsValue(FileAssociationOutcome outcome, int value) => Assert.AreEqual(value, (int)outcome);

	[TestMethod]
	public void FileAssociationOutcome_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(7, Enum.GetValues<FileAssociationOutcome>());
}
