namespace Nickelony.Toolkit.Windowing.Tests;

/// <summary>Pins the numeric value of every member of the enums of the package, because a host can persist or log them.</summary>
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
}
