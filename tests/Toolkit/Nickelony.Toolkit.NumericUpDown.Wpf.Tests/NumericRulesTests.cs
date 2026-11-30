namespace Nickelony.Toolkit.NumericUpDown.Wpf.Tests;

/// <summary>Verifies the value rules: rounding, limits, the step with and without a wrap-around, and the scrub and wheel arithmetic.</summary>
[TestClass]
public sealed class NumericRulesTests
{
	[TestMethod]
	[DataRow(2.5, 0, 3.0)]
	[DataRow(-2.5, 0, -3.0)]
	[DataRow(1.26, 1, 1.3)]
	[DataRow(1.24, 1, 1.2)]
	[DataRow(1.23456, -1, 1.23456)]
	[DataRow(0.30000000000000004, 1, 0.3)]
	public void Round_RoundsHalvesAwayFromZeroAndLeavesANegativeCountAlone(double value, int places, double expected)
	{
		Assert.AreEqual(expected, NumericRules.Round(value, places), 1e-12);
	}

	[TestMethod]
	[DataRow(-0.4, 0)]
	[DataRow(-0.0, -1)]
	public void Round_NeverGivesNegativeZero(double value, int places)
	{
		Assert.IsFalse(double.IsNegative(NumericRules.Round(value, places)));
	}

	[TestMethod]
	[DataRow(5.0, 0.0, 10.0, 5.0)]
	[DataRow(-5.0, 0.0, 10.0, 0.0)]
	[DataRow(15.0, 0.0, 10.0, 10.0)]
	public void Clamp_KeepsAValueBetweenTheLimits(double value, double minimum, double maximum, double expected)
	{
		Assert.AreEqual(expected, NumericRules.Clamp(value, minimum, maximum));
	}

	[TestMethod]
	public void Normalize_RoundsThenClamps()
	{
		Assert.AreEqual(10.0, NumericRules.Normalize(9.96, minimum: 0.0, maximum: 10.0, decimalPlaces: 1));
		Assert.AreEqual(9.5, NumericRules.Normalize(9.46, minimum: 0.0, maximum: 10.0, decimalPlaces: 1));
		Assert.AreEqual(10.0, NumericRules.Normalize(10.04, minimum: 0.0, maximum: 10.0, decimalPlaces: 1));
	}

	[TestMethod]
	[DataRow(5.0, 1.0, 6.0)]
	[DataRow(5.0, -1.0, 4.0)]
	[DataRow(10.0, 1.0, 10.0)]
	[DataRow(0.0, -1.0, 0.0)]
	[DataRow(9.5, 2.0, 10.0)]
	public void Step_StopsAtALimitWithoutAWrapAround(double value, double delta, double expected)
	{
		Assert.AreEqual(expected, NumericRules.Step(value, delta, minimum: 0.0, maximum: 10.0, wrapAround: false, decimalPlaces: -1));
	}

	[TestMethod]
	[DataRow(10.0, 1.0, 0.0)]
	[DataRow(0.0, -1.0, 10.0)]
	[DataRow(9.5, 1.0, 0.0)]
	[DataRow(9.0, 1.0, 10.0)]
	[DataRow(5.0, 1.0, 6.0)]
	public void Step_LandsOnTheOtherLimitWithAWrapAround(double value, double delta, double expected)
	{
		Assert.AreEqual(expected, NumericRules.Step(value, delta, minimum: 0.0, maximum: 10.0, wrapAround: true, decimalPlaces: -1));
	}

	[TestMethod]
	public void Step_NeverWrapsInARangeOfOneValue()
	{
		Assert.AreEqual(5.0, NumericRules.Step(5.0, 1.0, minimum: 5.0, maximum: 5.0, wrapAround: true, decimalPlaces: -1));
	}

	[TestMethod]
	public void Step_RoundsEachStepSoFractionsDoNotDrift()
	{
		double value = 0.0;

		for (int i = 0; i < 10; i++)
			value = NumericRules.Step(value, 0.1, minimum: 0.0, maximum: 10.0, wrapAround: false, decimalPlaces: 1);

		Assert.AreEqual(1.0, value);
	}

	[TestMethod]
	[DataRow(5.0, 5.0)]
	[DataRow(10.0, 10.0)]
	[DataRow(11.0, 1.0)]
	[DataRow(-1.0, 9.0)]
	[DataRow(25.0, 5.0)]
	[DataRow(-12.0, 8.0)]
	public void Wrap_CarriesTheOvershootInFromTheOppositeLimit(double value, double expected)
	{
		Assert.AreEqual(expected, NumericRules.Wrap(value, minimum: 0.0, maximum: 10.0), 1e-12);
	}

	[TestMethod]
	public void Wrap_ClampsARangeWithNoSpan()
	{
		Assert.AreEqual(5.0, NumericRules.Wrap(9.0, minimum: 5.0, maximum: 5.0));
	}

	[TestMethod]
	[DataRow(1.0, 0.0, 10.0)]
	[DataRow(1.0, 5.0, 5.0)]
	[DataRow(0.25, 0.0, 2.5)]
	public void LargeStep_IsTheLargeIncrementOrTenIncrements(double increment, double largeIncrement, double expected)
	{
		Assert.AreEqual(expected, NumericRules.LargeStep(increment, largeIncrement));
	}

	[TestMethod]
	public void ScrubStepPerPixel_FollowsTheModifiersAndTheSensitivity()
	{
		Assert.AreEqual(1.0, NumericRules.ScrubStepPerPixel(1.0, 0.0, coarse: false, fine: false, sensitivity: 1.0));
		Assert.AreEqual(10.0, NumericRules.ScrubStepPerPixel(1.0, 0.0, coarse: true, fine: false, sensitivity: 1.0));
		Assert.AreEqual(0.1, NumericRules.ScrubStepPerPixel(1.0, 0.0, coarse: false, fine: true, sensitivity: 1.0), 1e-12);
		Assert.AreEqual(10.0, NumericRules.ScrubStepPerPixel(1.0, 0.0, coarse: true, fine: true, sensitivity: 1.0));
		Assert.AreEqual(5.0, NumericRules.ScrubStepPerPixel(1.0, 5.0, coarse: true, fine: false, sensitivity: 1.0));
		Assert.AreEqual(2.0, NumericRules.ScrubStepPerPixel(1.0, 0.0, coarse: false, fine: false, sensitivity: 2.0));
	}

	[TestMethod]
	public void TakeWheelNotches_GivesOneNotchForOneNotchOfDelta()
	{
		double pending = 0.0;

		Assert.AreEqual(1, NumericRules.TakeWheelNotches(ref pending, 120));
		Assert.AreEqual(-1, NumericRules.TakeWheelNotches(ref pending, -120));
		Assert.AreEqual(3, NumericRules.TakeWheelNotches(ref pending, 360));
		Assert.AreEqual(0.0, pending);
	}

	[TestMethod]
	public void TakeWheelNotches_AddsUpTheSmallDeltasOfASmoothWheel()
	{
		double pending = 0.0;

		Assert.AreEqual(0, NumericRules.TakeWheelNotches(ref pending, 60));
		Assert.AreEqual(1, NumericRules.TakeWheelNotches(ref pending, 60));
		Assert.AreEqual(0, NumericRules.TakeWheelNotches(ref pending, 100));
		Assert.AreEqual(1, NumericRules.TakeWheelNotches(ref pending, 100));
		Assert.AreEqual(80.0, pending);
	}

	[TestMethod]
	public void TakeWheelNotches_DropsWhatIsLeftWhenTheWheelTurnsBack()
	{
		double pending = 0.0;

		Assert.AreEqual(0, NumericRules.TakeWheelNotches(ref pending, 100));
		Assert.AreEqual(0, NumericRules.TakeWheelNotches(ref pending, -100));
		Assert.AreEqual(-100.0, pending);
		Assert.AreEqual(0, NumericRules.TakeWheelNotches(ref pending, 0));
	}
}
