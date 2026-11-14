namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class WheelZoomAccumulatorTests
{
	[TestMethod]
	public void Add_AWholeNotch_GivesOneStepEachDirection()
	{
		var accumulator = new WheelZoomAccumulator(notchSize: 120.0);

		Assert.AreEqual(1, accumulator.Add(120.0));
		Assert.AreEqual(-1, accumulator.Add(-120.0));
	}

	[TestMethod]
	public void Add_SeveralNotchesInOneEvent_GiveSeveralSteps() => Assert.AreEqual(3, new WheelZoomAccumulator(120.0).Add(360.0));

	[TestMethod]
	public void Add_SmallTrackpadDeltas_WaitUntilTheyAddUpToANotch()
	{
		var accumulator = new WheelZoomAccumulator(notchSize: 120.0);

		int steps = 0;
		int firstStepAt = 0;

		for (int index = 1; index <= 10; index++)
		{
			int stepsOfEvent = accumulator.Add(30.0);

			if (stepsOfEvent != 0 && firstStepAt == 0)
				firstStepAt = index;

			steps += stepsOfEvent;
		}

		Assert.AreEqual(4, firstStepAt);
		Assert.AreEqual(2, steps);
	}

	[TestMethod]
	public void Add_TheRestOfAnEvent_IsKeptForTheNextOne()
	{
		var accumulator = new WheelZoomAccumulator(notchSize: 1.0);

		Assert.AreEqual(1, accumulator.Add(1.5));
		Assert.AreEqual(1, accumulator.Add(0.5));
	}

	[TestMethod]
	public void Add_ADeltaTheOtherWay_DropsTheRestAtOnce()
	{
		var accumulator = new WheelZoomAccumulator(notchSize: 120.0);

		Assert.AreEqual(0, accumulator.Add(90.0));
		Assert.AreEqual(0, accumulator.Add(-90.0));
		Assert.AreEqual(-1, accumulator.Add(-30.0));
	}

	[TestMethod]
	public void Add_AZeroOrAnInvalidDelta_AddsNothing()
	{
		var accumulator = new WheelZoomAccumulator(notchSize: 120.0);

		Assert.AreEqual(0, accumulator.Add(60.0));
		Assert.AreEqual(0, accumulator.Add(0.0));
		Assert.AreEqual(0, accumulator.Add(double.NaN));
		Assert.AreEqual(0, accumulator.Add(double.PositiveInfinity));
		Assert.AreEqual(1, accumulator.Add(60.0));
	}

	[TestMethod]
	public void Reset_DropsAnUnfinishedNotch()
	{
		var accumulator = new WheelZoomAccumulator(notchSize: 120.0);

		accumulator.Add(100.0);
		accumulator.Reset();

		Assert.AreEqual(0, accumulator.Add(100.0));
	}

	[TestMethod]
	[DataRow(0.0)]
	[DataRow(-1.0)]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	public void Constructor_ANotchThatIsNotAPositiveFiniteNumber_Throws(double notchSize) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WheelZoomAccumulator(notchSize));
}
