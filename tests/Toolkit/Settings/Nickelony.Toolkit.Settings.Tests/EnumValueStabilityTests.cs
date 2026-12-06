namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(JsonSettingsLoadOutcome.Unknown, 0)]
	[DataRow(JsonSettingsLoadOutcome.Read, 1)]
	[DataRow(JsonSettingsLoadOutcome.Missing, 2)]
	[DataRow(JsonSettingsLoadOutcome.Rejected, 3)]
	[DataRow(JsonSettingsLoadOutcome.Canceled, 4)]
	[DataRow(JsonSettingsLoadOutcome.Failed, 5)]
	public void JsonSettingsLoadOutcome_Member_KeepsItsValue(JsonSettingsLoadOutcome outcome, int value) => Assert.AreEqual(value, (int)outcome);

	[TestMethod]
	public void JsonSettingsLoadOutcome_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(6, Enum.GetValues<JsonSettingsLoadOutcome>());

	[TestMethod]
	[DataRow(JsonSettingsSaveOutcome.Unknown, 0)]
	[DataRow(JsonSettingsSaveOutcome.Saved, 1)]
	[DataRow(JsonSettingsSaveOutcome.Rejected, 2)]
	[DataRow(JsonSettingsSaveOutcome.Canceled, 3)]
	[DataRow(JsonSettingsSaveOutcome.Failed, 4)]
	[DataRow(JsonSettingsSaveOutcome.Conflict, 5)]
	[DataRow(JsonSettingsSaveOutcome.Merged, 6)]
	[DataRow(JsonSettingsSaveOutcome.PublishStateUnknown, 7)]
	public void JsonSettingsSaveOutcome_Member_KeepsItsValue(JsonSettingsSaveOutcome outcome, int value) => Assert.AreEqual(value, (int)outcome);

	[TestMethod]
	public void JsonSettingsSaveOutcome_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(8, Enum.GetValues<JsonSettingsSaveOutcome>());

	[TestMethod]
	[DataRow(JsonSettingsMismatchPolicy.Reject, 0)]
	[DataRow(JsonSettingsMismatchPolicy.UseDefault, 1)]
	public void JsonSettingsMismatchPolicy_Member_KeepsItsValue(JsonSettingsMismatchPolicy policy, int value) => Assert.AreEqual(value, (int)policy);

	[TestMethod]
	public void JsonSettingsMismatchPolicy_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(2, Enum.GetValues<JsonSettingsMismatchPolicy>());

	[TestMethod]
	[DataRow(JsonSettingsConflictPolicy.Refuse, 0)]
	[DataRow(JsonSettingsConflictPolicy.Merge, 1)]
	public void JsonSettingsConflictPolicy_Member_KeepsItsValue(JsonSettingsConflictPolicy policy, int value) => Assert.AreEqual(value, (int)policy);

	[TestMethod]
	public void JsonSettingsConflictPolicy_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(2, Enum.GetValues<JsonSettingsConflictPolicy>());
}
