namespace Nickelony.Toolkit.SingleInstance.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(SingleInstanceSendOutcome.Unknown, 0)]
	[DataRow(SingleInstanceSendOutcome.Delivered, 1)]
	[DataRow(SingleInstanceSendOutcome.Unavailable, 2)]
	[DataRow(SingleInstanceSendOutcome.Failed, 3)]
	[DataRow(SingleInstanceSendOutcome.Canceled, 4)]
	[DataRow(SingleInstanceSendOutcome.HeldByAnotherOwner, 5)]
	public void SingleInstanceSendOutcome_Member_KeepsItsValue(SingleInstanceSendOutcome outcome, int value) => Assert.AreEqual(value, (int)outcome);

	[TestMethod]
	public void SingleInstanceSendOutcome_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(6, Enum.GetValues<SingleInstanceSendOutcome>());

	[TestMethod]
	[DataRow(SingleInstanceAcquireOutcome.Unknown, 0)]
	[DataRow(SingleInstanceAcquireOutcome.Owner, 1)]
	[DataRow(SingleInstanceAcquireOutcome.AlreadyOwned, 2)]
	[DataRow(SingleInstanceAcquireOutcome.Unavailable, 3)]
	public void SingleInstanceAcquireOutcome_Member_KeepsItsValue(SingleInstanceAcquireOutcome outcome, int value) =>
		Assert.AreEqual(value, (int)outcome);

	[TestMethod]
	public void SingleInstanceAcquireOutcome_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(4, Enum.GetValues<SingleInstanceAcquireOutcome>());

	[TestMethod]
	[DataRow(SingleInstanceCloseOutcome.Unknown, 0)]
	[DataRow(SingleInstanceCloseOutcome.NotRunning, 1)]
	[DataRow(SingleInstanceCloseOutcome.Closed, 2)]
	[DataRow(SingleInstanceCloseOutcome.Refused, 3)]
	[DataRow(SingleInstanceCloseOutcome.StillRunning, 4)]
	[DataRow(SingleInstanceCloseOutcome.Unanswered, 5)]
	[DataRow(SingleInstanceCloseOutcome.Unreachable, 6)]
	[DataRow(SingleInstanceCloseOutcome.Failed, 7)]
	[DataRow(SingleInstanceCloseOutcome.Canceled, 8)]
	public void SingleInstanceCloseOutcome_Member_KeepsItsValue(SingleInstanceCloseOutcome outcome, int value) =>
		Assert.AreEqual(value, (int)outcome);

	[TestMethod]
	public void SingleInstanceCloseOutcome_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(9, Enum.GetValues<SingleInstanceCloseOutcome>());
}
