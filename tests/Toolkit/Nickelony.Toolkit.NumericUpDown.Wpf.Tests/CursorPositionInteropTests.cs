namespace Nickelony.Toolkit.NumericUpDown.Wpf.Tests;

/// <summary>Verifies how a cursor that was sent to a position is judged to have landed there, with no real cursor.</summary>
[TestClass]
public sealed class CursorPositionInteropTests
{
	[TestMethod]
	[DataRow(100, 200, 100, 200, true)]
	[DataRow(100, 200, 101, 199, true)]
	[DataRow(100, 200, 102, 200, false)]
	[DataRow(100, 200, 100, 150, false)]
	[DataRow(-5, 0, -5, 0, true)]
	public void LandedNear_AcceptsAPixelOfRoundingAndNothingMore(int targetX, int targetY, int landedX, int landedY, bool expected)
	{
		Assert.AreEqual(expected, CursorPositionInterop.LandedNear(targetX, targetY, landedX, landedY));
	}
}
