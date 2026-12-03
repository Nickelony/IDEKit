namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(FileNameStyle.Windows, 0)]
	[DataRow(FileNameStyle.Linux, 1)]
	[DataRow(FileNameStyle.MacOS, 2)]
	[DataRow(FileNameStyle.Portable, 3)]
	public void FileNameStyle_Member_KeepsItsValue(FileNameStyle member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(FileOperationStepKind.CreateFolder, 0)]
	[DataRow(FileOperationStepKind.CreateFile, 1)]
	[DataRow(FileOperationStepKind.Move, 2)]
	[DataRow(FileOperationStepKind.Copy, 3)]
	[DataRow(FileOperationStepKind.Delete, 4)]
	[DataRow(FileOperationStepKind.Restore, 5)]
	public void FileOperationStepKind_Member_KeepsItsValue(FileOperationStepKind member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(FileConflictPolicy.KeepBoth, 0)]
	[DataRow(FileConflictPolicy.Skip, 1)]
	[DataRow(FileConflictPolicy.Overwrite, 2)]
	[DataRow(FileConflictPolicy.Cancel, 3)]
	public void FileConflictPolicy_Member_KeepsItsValue(FileConflictPolicy member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(FileOperationOutcome.Unknown, 0)]
	[DataRow(FileOperationOutcome.Completed, 1)]
	[DataRow(FileOperationOutcome.Partial, 2)]
	[DataRow(FileOperationOutcome.Canceled, 3)]
	[DataRow(FileOperationOutcome.Failed, 4)]
	[DataRow(FileOperationOutcome.Refused, 5)]
	public void FileOperationOutcome_Member_KeepsItsValue(FileOperationOutcome member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(FileTransferMode.Move, 0)]
	[DataRow(FileTransferMode.Copy, 1)]
	public void FileTransferMode_Member_KeepsItsValue(FileTransferMode member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(FileOperationSeverity.Error, 0)]
	[DataRow(FileOperationSeverity.Warning, 1)]
	public void FileOperationSeverity_Member_KeepsItsValue(FileOperationSeverity member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	public void TheEnums_HaveNoMemberBeyondThePinnedOnes()
	{
		Assert.AreEqual(4, Enum.GetValues<FileNameStyle>().Length);
		Assert.AreEqual(6, Enum.GetValues<FileOperationStepKind>().Length);
		Assert.AreEqual(4, Enum.GetValues<FileConflictPolicy>().Length);
		Assert.AreEqual(6, Enum.GetValues<FileOperationOutcome>().Length);
		Assert.AreEqual(2, Enum.GetValues<FileTransferMode>().Length);
		Assert.AreEqual(2, Enum.GetValues<FileOperationSeverity>().Length);
	}
}
