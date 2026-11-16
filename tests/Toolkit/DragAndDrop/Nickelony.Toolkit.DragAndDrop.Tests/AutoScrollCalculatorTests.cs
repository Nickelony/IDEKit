namespace Nickelony.Toolkit.DragAndDrop.Tests;

[TestClass]
public sealed class AutoScrollCalculatorTests
{
	[TestMethod]
	public void GetStep_InTheMiddle_IsZero() => Assert.AreEqual(0.0, AutoScrollCalculator.GetStep(position: 200.0, viewportExtent: 400.0));

	[TestMethod]
	public void GetStep_NearTheTop_IsNegative() => Assert.IsLessThan(0.0, AutoScrollCalculator.GetStep(position: 10.0, viewportExtent: 400.0));

	[TestMethod]
	public void GetStep_NearTheBottom_IsPositive() => Assert.IsGreaterThan(0.0, AutoScrollCalculator.GetStep(position: 390.0, viewportExtent: 400.0));

	[TestMethod]
	public void GetStep_GrowsTowardTheEdgeAndStopsAtTheCap()
	{
		double shallow = AutoScrollCalculator.GetStep(30.0, 400.0);
		double deep = AutoScrollCalculator.GetStep(2.0, 400.0);
		double beyond = AutoScrollCalculator.GetStep(-100.0, 400.0);

		Assert.IsLessThan(Math.Abs(deep), Math.Abs(shallow));
		Assert.AreEqual(-10.0, deep, 0.5);
		Assert.AreEqual(deep, beyond, 2.0);
		Assert.IsGreaterThanOrEqualTo(-14.0, beyond);
	}

	[TestMethod]
	public void GetStep_JustInsideTheEdgeBand_ScrollsAtLeastOneUnit() => Assert.AreEqual(-1.0, AutoScrollCalculator.GetStep(34.9, 400.0));

	[TestMethod]
	public void GetStep_OfATinyViewport_UsesAQuarterOfItsHeightAsTheBand()
	{
		Assert.AreEqual(0.0, AutoScrollCalculator.GetStep(position: 30.0, viewportExtent: 60.0));
		Assert.IsLessThan(0.0, AutoScrollCalculator.GetStep(position: 5.0, viewportExtent: 60.0));
	}

	[TestMethod]
	public void GetStep_OfAnEmptyViewport_IsZero() => Assert.AreEqual(0.0, AutoScrollCalculator.GetStep(0.0, 0.0));
}
