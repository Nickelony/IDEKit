namespace Nickelony.Toolkit.DragAndDrop.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(InputModifiers.None, 0)]
	[DataRow(InputModifiers.Primary, 1)]
	[DataRow(InputModifiers.Shift, 2)]
	[DataRow(InputModifiers.Alt, 4)]
	[DataRow(InputModifiers.Secondary, 8)]
	public void InputModifiers_Member_KeepsItsValue(InputModifiers member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(TransferEffects.None, 0)]
	[DataRow(TransferEffects.Move, 1)]
	[DataRow(TransferEffects.Copy, 2)]
	[DataRow(TransferEffects.Link, 4)]
	public void TransferEffects_Member_KeepsItsValue(TransferEffects member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(DropPlacementKind.Inside, 0)]
	[DataRow(DropPlacementKind.Before, 1)]
	[DataRow(DropPlacementKind.After, 2)]
	[DataRow(DropPlacementKind.FirstChild, 3)]
	public void DropPlacementKind_Member_KeepsItsValue(DropPlacementKind member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(DropZonePolicy.Reorderable, 0)]
	[DataRow(DropZonePolicy.Sorted, 1)]
	public void DropZonePolicy_Member_KeepsItsValue(DropZonePolicy member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(DropIndicatorKind.None, 0)]
	[DataRow(DropIndicatorKind.Line, 1)]
	[DataRow(DropIndicatorKind.Item, 2)]
	[DataRow(DropIndicatorKind.Subtree, 3)]
	[DataRow(DropIndicatorKind.Target, 4)]
	public void DropIndicatorKind_Member_KeepsItsValue(DropIndicatorKind member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(TransferOutcome.Unknown, 0)]
	[DataRow(TransferOutcome.Completed, 1)]
	[DataRow(TransferOutcome.Partial, 2)]
	[DataRow(TransferOutcome.Canceled, 3)]
	[DataRow(TransferOutcome.Failed, 4)]
	[DataRow(TransferOutcome.Reported, 5)]
	public void TransferOutcome_Member_KeepsItsValue(TransferOutcome member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	public void TheEnums_HaveNoMemberBeyondThePinnedOnes()
	{
		Assert.AreEqual(5, Enum.GetValues<InputModifiers>().Length);
		Assert.AreEqual(4, Enum.GetValues<TransferEffects>().Length);
		Assert.AreEqual(4, Enum.GetValues<DropPlacementKind>().Length);
		Assert.AreEqual(2, Enum.GetValues<DropZonePolicy>().Length);
		Assert.AreEqual(5, Enum.GetValues<DropIndicatorKind>().Length);
		Assert.AreEqual(6, Enum.GetValues<TransferOutcome>().Length);
	}
}
