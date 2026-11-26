namespace Nickelony.Toolkit.Modal.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(ModalButtonRoles.None, 0)]
	[DataRow(ModalButtonRoles.Default, 1)]
	[DataRow(ModalButtonRoles.Cancel, 2)]
	public void ModalButtonRoles_Member_KeepsItsValue(ModalButtonRoles member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(ModalPresentationMode.Automatic, 0)]
	[DataRow(ModalPresentationMode.Window, 1)]
	[DataRow(ModalPresentationMode.Overlay, 2)]
	public void ModalPresentationMode_Member_KeepsItsValue(ModalPresentationMode member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(ModalOutcome.Unknown, 0)]
	[DataRow(ModalOutcome.Completed, 1)]
	[DataRow(ModalOutcome.Dismissed, 2)]
	public void ModalOutcome_Member_KeepsItsValue(ModalOutcome member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	public void TheEnums_HaveNoMemberBeyondThePinnedOnes()
	{
		Assert.AreEqual(3, Enum.GetValues<ModalButtonRoles>().Length);
		Assert.AreEqual(3, Enum.GetValues<ModalPresentationMode>().Length);
		Assert.AreEqual(3, Enum.GetValues<ModalOutcome>().Length);
	}
}
