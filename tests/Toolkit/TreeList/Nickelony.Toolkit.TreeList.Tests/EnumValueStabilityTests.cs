namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>Pins the numeric value of every member of the enums of the package, because a host can persist or log them.</summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(TreeListSelectionMode.None, 0)]
	[DataRow(TreeListSelectionMode.SingleItem, 1)]
	[DataRow(TreeListSelectionMode.Extended, 2)]
	public void TreeListSelectionMode_Member_KeepsItsValue(TreeListSelectionMode member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(InputModifiers.None, 0)]
	[DataRow(InputModifiers.Control, 1)]
	[DataRow(InputModifiers.Shift, 2)]
	[DataRow(InputModifiers.Alt, 4)]
	[DataRow(InputModifiers.Meta, 8)]
	public void InputModifiers_Member_KeepsItsValue(InputModifiers member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(TransferEffects.None, 0)]
	[DataRow(TransferEffects.Move, 1)]
	[DataRow(TransferEffects.Copy, 2)]
	[DataRow(TransferEffects.Link, 4)]
	public void TransferEffects_Member_KeepsItsValue(TransferEffects member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(TreeListRowKind.Item, 0)]
	[DataRow(TreeListRowKind.Placeholder, 1)]
	[DataRow(TreeListRowKind.Loading, 2)]
	[DataRow(TreeListRowKind.Error, 3)]
	public void TreeListRowKind_Member_KeepsItsValue(TreeListRowKind member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(TreeListChangeKind.Reset, 0)]
	[DataRow(TreeListChangeKind.Invalidated, 1)]
	[DataRow(TreeListChangeKind.Replaced, 2)]
	public void TreeListChangeKind_Member_KeepsItsValue(TreeListChangeKind member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(TreeListEditKind.Rename, 0)]
	[DataRow(TreeListEditKind.Create, 1)]
	public void TreeListEditKind_Member_KeepsItsValue(TreeListEditKind member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(TreeListEditSeverity.Error, 0)]
	[DataRow(TreeListEditSeverity.Warning, 1)]
	public void TreeListEditSeverity_Member_KeepsItsValue(TreeListEditSeverity member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(TreeListEditOutcome.Unknown, 0)]
	[DataRow(TreeListEditOutcome.Committed, 1)]
	[DataRow(TreeListEditOutcome.Rejected, 2)]
	[DataRow(TreeListEditOutcome.Failed, 3)]
	[DataRow(TreeListEditOutcome.Canceled, 4)]
	public void TreeListEditOutcome_Member_KeepsItsValue(TreeListEditOutcome member, int value) => Assert.AreEqual(value, (int)member);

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
	[DataRow(DropIndicatorKind.Row, 2)]
	[DataRow(DropIndicatorKind.Subtree, 3)]
	[DataRow(DropIndicatorKind.Root, 4)]
	public void DropIndicatorKind_Member_KeepsItsValue(DropIndicatorKind member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(TransferOutcome.Unknown, 0)]
	[DataRow(TransferOutcome.Completed, 1)]
	[DataRow(TransferOutcome.Partial, 2)]
	[DataRow(TransferOutcome.Canceled, 3)]
	[DataRow(TransferOutcome.Failed, 4)]
	public void TransferOutcome_Member_KeepsItsValue(TransferOutcome member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(UndoOutcome.Unknown, 0)]
	[DataRow(UndoOutcome.Applied, 1)]
	[DataRow(UndoOutcome.NothingToApply, 2)]
	[DataRow(UndoOutcome.Refused, 3)]
	[DataRow(UndoOutcome.Failed, 4)]
	[DataRow(UndoOutcome.Canceled, 5)]
	public void UndoOutcome_Member_KeepsItsValue(UndoOutcome member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(TreeListKeyKind.Up, 0)]
	[DataRow(TreeListKeyKind.Down, 1)]
	[DataRow(TreeListKeyKind.PageUp, 2)]
	[DataRow(TreeListKeyKind.PageDown, 3)]
	[DataRow(TreeListKeyKind.Home, 4)]
	[DataRow(TreeListKeyKind.End, 5)]
	[DataRow(TreeListKeyKind.Left, 6)]
	[DataRow(TreeListKeyKind.Right, 7)]
	[DataRow(TreeListKeyKind.Space, 8)]
	[DataRow(TreeListKeyKind.Enter, 9)]
	[DataRow(TreeListKeyKind.Rename, 10)]
	[DataRow(TreeListKeyKind.Delete, 11)]
	[DataRow(TreeListKeyKind.ExpandSubtree, 12)]
	[DataRow(TreeListKeyKind.SelectAll, 13)]
	[DataRow(TreeListKeyKind.Escape, 14)]
	[DataRow(TreeListKeyKind.Cut, 15)]
	[DataRow(TreeListKeyKind.Copy, 16)]
	[DataRow(TreeListKeyKind.Paste, 17)]
	[DataRow(TreeListKeyKind.Filter, 18)]
	public void TreeListKeyKind_Member_KeepsItsValue(TreeListKeyKind member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(TreeListClipboardKind.Cut, 0)]
	[DataRow(TreeListClipboardKind.Copy, 1)]
	[DataRow(TreeListClipboardKind.Paste, 2)]
	public void TreeListClipboardKind_Member_KeepsItsValue(TreeListClipboardKind member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	public void TheEnums_HaveNoMemberBeyondThePinnedOnes()
	{
		Assert.AreEqual(3, Enum.GetValues<TreeListSelectionMode>().Length);
		Assert.AreEqual(5, Enum.GetValues<InputModifiers>().Length);
		Assert.AreEqual(4, Enum.GetValues<TransferEffects>().Length);
		Assert.AreEqual(4, Enum.GetValues<TreeListRowKind>().Length);
		Assert.AreEqual(3, Enum.GetValues<TreeListChangeKind>().Length);
		Assert.AreEqual(2, Enum.GetValues<TreeListEditKind>().Length);
		Assert.AreEqual(2, Enum.GetValues<TreeListEditSeverity>().Length);
		Assert.AreEqual(5, Enum.GetValues<TreeListEditOutcome>().Length);
		Assert.AreEqual(3, Enum.GetValues<NameSelectionMode>().Length);
		Assert.AreEqual(4, Enum.GetValues<DropPlacementKind>().Length);
		Assert.AreEqual(2, Enum.GetValues<DropZonePolicy>().Length);
		Assert.AreEqual(5, Enum.GetValues<DropIndicatorKind>().Length);
		Assert.AreEqual(5, Enum.GetValues<TransferOutcome>().Length);
		Assert.AreEqual(6, Enum.GetValues<UndoOutcome>().Length);
		Assert.AreEqual(19, Enum.GetValues<TreeListKeyKind>().Length);
		Assert.AreEqual(3, Enum.GetValues<TreeListClipboardKind>().Length);
	}
}
