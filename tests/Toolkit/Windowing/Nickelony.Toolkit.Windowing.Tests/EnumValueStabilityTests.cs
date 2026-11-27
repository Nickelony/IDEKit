namespace Nickelony.Toolkit.Windowing.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(NativeWindowKind.Unknown, 0)]
	[DataRow(NativeWindowKind.Win32, 1)]
	[DataRow(NativeWindowKind.Cocoa, 2)]
	[DataRow(NativeWindowKind.X11, 3)]
	public void NativeWindowKind_Member_KeepsItsValue(NativeWindowKind kind, int value) => Assert.AreEqual(value, (int)kind);

	[TestMethod]
	public void NativeWindowKind_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(4, Enum.GetValues<NativeWindowKind>());

	[TestMethod]
	[DataRow(TaskbarProgressState.None, 0)]
	[DataRow(TaskbarProgressState.Indeterminate, 1)]
	[DataRow(TaskbarProgressState.Normal, 2)]
	[DataRow(TaskbarProgressState.Error, 3)]
	[DataRow(TaskbarProgressState.Paused, 4)]
	public void TaskbarProgressState_Member_KeepsItsValue(TaskbarProgressState state, int value) => Assert.AreEqual(value, (int)state);

	[TestMethod]
	public void TaskbarProgressState_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(5, Enum.GetValues<TaskbarProgressState>());

	[TestMethod]
	[DataRow(WindowCloseReason.Normal, 0)]
	[DataRow(WindowCloseReason.SessionEnding, 1)]
	public void WindowCloseReason_Member_KeepsItsValue(WindowCloseReason reason, int value) => Assert.AreEqual(value, (int)reason);

	[TestMethod]
	public void WindowCloseReason_HasNoMemberBeyondThePinnedOnes() => Assert.HasCount(2, Enum.GetValues<WindowCloseReason>());
}
