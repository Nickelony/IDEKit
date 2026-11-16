namespace Nickelony.Toolkit.ColorPicker.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	[DataRow(ColorSwatchActionKind.Choose, 0)]
	[DataRow(ColorSwatchActionKind.Assign, 1)]
	[DataRow(ColorSwatchActionKind.Clear, 2)]
	[DataRow(ColorSwatchActionKind.Commit, 3)]
	public void ColorSwatchActionKind_Member_KeepsItsValue(ColorSwatchActionKind member, int value) => Assert.AreEqual(value, (int)member);
}
