namespace Nickelony.Toolkit.MessageBox.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(MessageBoxButtons.OK, 0)]
	[DataRow(MessageBoxButtons.OKCancel, 1)]
	[DataRow(MessageBoxButtons.AbortRetryIgnore, 2)]
	[DataRow(MessageBoxButtons.YesNoCancel, 3)]
	[DataRow(MessageBoxButtons.YesNo, 4)]
	[DataRow(MessageBoxButtons.RetryCancel, 5)]
	[DataRow(MessageBoxButtons.CancelTryContinue, 6)]
	public void MessageBoxButtons_Member_KeepsItsValue(MessageBoxButtons member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(MessageBoxIcon.None, 0)]
	[DataRow(MessageBoxIcon.Question, 1)]
	[DataRow(MessageBoxIcon.Error, 2)]
	[DataRow(MessageBoxIcon.Warning, 3)]
	[DataRow(MessageBoxIcon.Information, 4)]
	public void MessageBoxIcon_Member_KeepsItsValue(MessageBoxIcon member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(MessageBoxDefaultButton.None, -1)]
	[DataRow(MessageBoxDefaultButton.Button1, 0)]
	[DataRow(MessageBoxDefaultButton.Button2, 1)]
	[DataRow(MessageBoxDefaultButton.Button3, 2)]
	public void MessageBoxDefaultButton_Member_KeepsItsValue(MessageBoxDefaultButton member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(MessageBoxOutcome.None, 0)]
	[DataRow(MessageBoxOutcome.OK, 1)]
	[DataRow(MessageBoxOutcome.Cancel, 2)]
	[DataRow(MessageBoxOutcome.Abort, 3)]
	[DataRow(MessageBoxOutcome.Retry, 4)]
	[DataRow(MessageBoxOutcome.Ignore, 5)]
	[DataRow(MessageBoxOutcome.Yes, 6)]
	[DataRow(MessageBoxOutcome.No, 7)]
	[DataRow(MessageBoxOutcome.TryAgain, 8)]
	[DataRow(MessageBoxOutcome.Continue, 9)]
	public void MessageBoxOutcome_Member_KeepsItsValue(MessageBoxOutcome member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(MessageBoxButtonRoles.None, 0)]
	[DataRow(MessageBoxButtonRoles.Default, 1)]
	[DataRow(MessageBoxButtonRoles.Cancel, 2)]
	public void MessageBoxButtonRoles_Member_KeepsItsValue(MessageBoxButtonRoles member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	[DataRow(MessageBoxPresentationMode.Automatic, 0)]
	[DataRow(MessageBoxPresentationMode.Window, 1)]
	[DataRow(MessageBoxPresentationMode.Overlay, 2)]
	public void MessageBoxPresentationMode_Member_KeepsItsValue(MessageBoxPresentationMode member, int value) => Assert.AreEqual(value, (int)member);

	[TestMethod]
	public void TheEnums_HaveNoMemberBeyondThePinnedOnes()
	{
		Assert.AreEqual(7, Enum.GetValues<MessageBoxButtons>().Length);
		Assert.AreEqual(5, Enum.GetValues<MessageBoxIcon>().Length);
		Assert.AreEqual(4, Enum.GetValues<MessageBoxDefaultButton>().Length);
		Assert.AreEqual(10, Enum.GetValues<MessageBoxOutcome>().Length);
		Assert.AreEqual(3, Enum.GetValues<MessageBoxButtonRoles>().Length);
		Assert.AreEqual(3, Enum.GetValues<MessageBoxPresentationMode>().Length);
	}
}
