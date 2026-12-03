namespace Nickelony.Toolkit.Tasks.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(ProblemSeverity.Error, 1)]
	[DataRow(ProblemSeverity.Warning, 2)]
	[DataRow(ProblemSeverity.Information, 3)]
	public void ProblemSeverity_Member_KeepsItsValue(ProblemSeverity severity, int value) => Assert.AreEqual(value, (int)severity);

	[TestMethod]
	public void ProblemSeverity_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(3, Enum.GetValues<ProblemSeverity>());

	[TestMethod]
	[DataRow(ProblemFileLocationMode.Absolute, 1)]
	[DataRow(ProblemFileLocationMode.Relative, 2)]
	[DataRow(ProblemFileLocationMode.AutoDetect, 3)]
	public void ProblemFileLocationMode_Member_KeepsItsValue(ProblemFileLocationMode mode, int value) => Assert.AreEqual(value, (int)mode);

	[TestMethod]
	public void ProblemFileLocationMode_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(3, Enum.GetValues<ProblemFileLocationMode>());

	[TestMethod]
	[DataRow(TaskRunOutcome.Unknown, 0)]
	[DataRow(TaskRunOutcome.Exited, 1)]
	[DataRow(TaskRunOutcome.Canceled, 2)]
	[DataRow(TaskRunOutcome.StartFailed, 3)]
	[DataRow(TaskRunOutcome.UnresolvedVariables, 4)]
	public void TaskRunOutcome_Member_KeepsItsValue(TaskRunOutcome outcome, int value) => Assert.AreEqual(value, (int)outcome);

	[TestMethod]
	public void TaskRunOutcome_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(5, Enum.GetValues<TaskRunOutcome>());
}
