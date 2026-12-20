namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(UndoOutcome.Unknown, 0)]
	[DataRow(UndoOutcome.Applied, 1)]
	[DataRow(UndoOutcome.NothingToApply, 2)]
	[DataRow(UndoOutcome.Refused, 3)]
	[DataRow(UndoOutcome.Failed, 4)]
	[DataRow(UndoOutcome.Canceled, 5)]
	[DataRow(UndoOutcome.NotByAuthor, 6)]
	[DataRow(UndoOutcome.Incomplete, 7)]
	public void UndoOutcome_Member_KeepsItsValue(UndoOutcome member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(UndoReadinessKind.Ready, 0)]
	[DataRow(UndoReadinessKind.Blocked, 1)]
	[DataRow(UndoReadinessKind.Obsolete, 2)]
	public void UndoReadinessKind_Member_KeepsItsValue(UndoReadinessKind member, int value) => Assert.AreEqual(value, (int)member);
}
