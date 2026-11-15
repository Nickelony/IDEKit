namespace Nickelony.Toolkit.DragAndDrop.Tests;

[TestClass]
public sealed class AutoScrollOperationsTests
{
	[TestMethod]
	public void GetStep_InTheMiddle_IsZero() => Assert.AreEqual(0.0, AutoScrollOperations.GetStep(position: 200.0, viewportExtent: 400.0));

	[TestMethod]
	public void GetStep_NearTheTop_IsNegative() => Assert.IsLessThan(0.0, AutoScrollOperations.GetStep(position: 10.0, viewportExtent: 400.0));

	[TestMethod]
	public void GetStep_NearTheBottom_IsPositive() => Assert.IsGreaterThan(0.0, AutoScrollOperations.GetStep(position: 390.0, viewportExtent: 400.0));

	[TestMethod]
	public void GetStep_GrowsTowardTheEdgeAndStopsAtTheCap()
	{
		double shallow = AutoScrollOperations.GetStep(30.0, 400.0);
		double deep = AutoScrollOperations.GetStep(2.0, 400.0);
		double beyond = AutoScrollOperations.GetStep(-100.0, 400.0);

		Assert.IsLessThan(Math.Abs(deep), Math.Abs(shallow));
		Assert.AreEqual(-10.0, deep, 0.5);
		Assert.AreEqual(deep, beyond, 2.0);
		Assert.IsGreaterThanOrEqualTo(-14.0, beyond);
	}

	[TestMethod]
	public void GetStep_JustInsideTheEdgeBand_ScrollsAtLeastOneUnit() => Assert.AreEqual(-1.0, AutoScrollOperations.GetStep(34.9, 400.0));

	[TestMethod]
	public void GetStep_OfATinyViewport_UsesAQuarterOfItsHeightAsTheBand()
	{
		Assert.AreEqual(0.0, AutoScrollOperations.GetStep(position: 30.0, viewportExtent: 60.0));
		Assert.IsLessThan(0.0, AutoScrollOperations.GetStep(position: 5.0, viewportExtent: 60.0));
	}

	[TestMethod]
	public void GetStep_OfAnEmptyViewport_IsZero() => Assert.AreEqual(0.0, AutoScrollOperations.GetStep(0.0, 0.0));
}
