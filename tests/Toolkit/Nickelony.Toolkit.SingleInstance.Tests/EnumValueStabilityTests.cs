namespace Nickelony.Toolkit.SingleInstance.Tests;

/// <summary>Pins the numeric value of every member of the enums of the package, because a host can persist or log them.</summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(SingleInstanceSendOutcome.Unknown, 0)]
	[DataRow(SingleInstanceSendOutcome.Delivered, 1)]
	[DataRow(SingleInstanceSendOutcome.Unavailable, 2)]
	[DataRow(SingleInstanceSendOutcome.Failed, 3)]
	[DataRow(SingleInstanceSendOutcome.Canceled, 4)]
	public void SingleInstanceSendOutcome_Member_KeepsItsValue(SingleInstanceSendOutcome outcome, int value) => Assert.AreEqual(value, (int)outcome);

	[TestMethod]
	public void SingleInstanceSendOutcome_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(5, Enum.GetValues<SingleInstanceSendOutcome>());
}
