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
	[DataRow(UndoOutcome.Incomplete, 6)]
	public void UndoOutcome_Member_KeepsItsValue(UndoOutcome member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(UndoReadinessKind.Ready, 0)]
	[DataRow(UndoReadinessKind.Blocked, 1)]
	[DataRow(UndoReadinessKind.Obsolete, 2)]
	public void UndoReadinessKind_Member_KeepsItsValue(UndoReadinessKind member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(UndoStepChangeKind.Recorded, 0)]
	[DataRow(UndoStepChangeKind.Extended, 1)]
	[DataRow(UndoStepChangeKind.Undone, 2)]
	[DataRow(UndoStepChangeKind.Redone, 3)]
	[DataRow(UndoStepChangeKind.Joined, 4)]
	[DataRow(UndoStepChangeKind.Dropped, 5)]
	public void UndoStepChangeKind_Member_KeepsItsValue(UndoStepChangeKind member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(UndoDropKind.LimitReached, 0)]
	[DataRow(UndoDropKind.RedoEnded, 1)]
	[DataRow(UndoDropKind.Obsolete, 2)]
	[DataRow(UndoDropKind.Failed, 3)]
	[DataRow(UndoDropKind.Barrier, 4)]
	[DataRow(UndoDropKind.Discarded, 5)]
	[DataRow(UndoDropKind.Cleared, 6)]
	public void UndoDropKind_Member_KeepsItsValue(UndoDropKind member, int value) => Assert.AreEqual(value, (int)member);
}
