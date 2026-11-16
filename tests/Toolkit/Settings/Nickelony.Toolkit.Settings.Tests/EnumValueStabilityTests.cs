namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(JsonDocumentLoadOutcome.Unknown, 0)]
	[DataRow(JsonDocumentLoadOutcome.Read, 1)]
	[DataRow(JsonDocumentLoadOutcome.Missing, 2)]
	[DataRow(JsonDocumentLoadOutcome.Rejected, 3)]
	[DataRow(JsonDocumentLoadOutcome.Canceled, 4)]
	public void JsonDocumentLoadOutcome_Member_KeepsItsValue(JsonDocumentLoadOutcome outcome, int value) => Assert.AreEqual(value, (int)outcome);

	[TestMethod]
	public void JsonDocumentLoadOutcome_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(5, Enum.GetValues<JsonDocumentLoadOutcome>());

	[TestMethod]
	[DataRow(JsonDocumentSaveOutcome.Unknown, 0)]
	[DataRow(JsonDocumentSaveOutcome.Saved, 1)]
	[DataRow(JsonDocumentSaveOutcome.Rejected, 2)]
	[DataRow(JsonDocumentSaveOutcome.Canceled, 3)]
	[DataRow(JsonDocumentSaveOutcome.Failed, 4)]
	[DataRow(JsonDocumentSaveOutcome.Conflict, 5)]
	[DataRow(JsonDocumentSaveOutcome.Merged, 6)]
	public void JsonDocumentSaveOutcome_Member_KeepsItsValue(JsonDocumentSaveOutcome outcome, int value) => Assert.AreEqual(value, (int)outcome);

	[TestMethod]
	public void JsonDocumentSaveOutcome_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(7, Enum.GetValues<JsonDocumentSaveOutcome>());

	[TestMethod]
	[DataRow(JsonDocumentMismatchPolicy.Reject, 0)]
	[DataRow(JsonDocumentMismatchPolicy.UseDefault, 1)]
	public void JsonDocumentMismatchPolicy_Member_KeepsItsValue(JsonDocumentMismatchPolicy policy, int value) => Assert.AreEqual(value, (int)policy);

	[TestMethod]
	public void JsonDocumentMismatchPolicy_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(2, Enum.GetValues<JsonDocumentMismatchPolicy>());

	[TestMethod]
	[DataRow(JsonDocumentConflictPolicy.Refuse, 0)]
	[DataRow(JsonDocumentConflictPolicy.Merge, 1)]
	public void JsonDocumentConflictPolicy_Member_KeepsItsValue(JsonDocumentConflictPolicy policy, int value) => Assert.AreEqual(value, (int)policy);

	[TestMethod]
	public void JsonDocumentConflictPolicy_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(2, Enum.GetValues<JsonDocumentConflictPolicy>());
}
