namespace Nickelony.Toolkit.OperationTracking.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(OperationState.Unknown, 0)]
	[DataRow(OperationState.Running, 1)]
	[DataRow(OperationState.Completed, 2)]
	[DataRow(OperationState.Failed, 3)]
	[DataRow(OperationState.Canceled, 4)]
	public void OperationState_Member_KeepsItsValue(OperationState state, int value) => Assert.AreEqual(value, (int)state);

	[TestMethod]
	public void OperationState_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(5, Enum.GetValues<OperationState>());
}
