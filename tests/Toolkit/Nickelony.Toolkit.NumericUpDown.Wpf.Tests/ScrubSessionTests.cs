namespace Nickelony.Toolkit.NumericUpDown.Wpf.Tests;

/// <summary>Verifies the arithmetic of a drag to scrub, with no window and no pointer.</summary>
[TestClass]
public sealed class ScrubSessionTests
{
	private const double Width = 100.0;

	private static ScrubSession Create(
		double start = 10.0,
		double startX = 50.0,
		bool wrapAround = false,
		int decimalPlaces = -1,
		double minimum = 0.0,
		double maximum = 100.0
	) => new(start, startX, minimum, maximum, wrapAround, decimalPlaces);

	[TestMethod]
	public void TryMove_ChangesTheValueByTheStepForEachPixel()
	{
		ScrubSession session = Create();

		Assert.IsTrue(session.TryMove(60.0, Width, step: 1.0, sensitivity: 1.0));
		Assert.AreEqual(20.0, session.Value);

		Assert.IsTrue(session.TryMove(55.0, Width, step: 2.0, sensitivity: 1.0));
		Assert.AreEqual(10.0, session.Value);
		Assert.AreEqual(10.0, session.StartValue);
	}

	[TestMethod]
	public void TryMove_ScalesTheTravelBySensitivity()
	{
		ScrubSession session = Create();

		_ = session.TryMove(70.0, Width, step: 1.0, sensitivity: 0.5);

		Assert.AreEqual(20.0, session.Value);
	}

	[TestMethod]
	public void TryMove_AppliesTheStepOfEachMoveSoAModifierMidDragOnlyAffectsWhatFollows()
	{
		ScrubSession session = Create();

		_ = session.TryMove(55.0, Width, step: 1.0, sensitivity: 1.0);
		_ = session.TryMove(60.0, Width, step: 10.0, sensitivity: 1.0);

		Assert.AreEqual(65.0, session.Value);
	}

	[TestMethod]
	[DataRow(0.8)]
	[DataRow(2.0 / 3.0)]
	public void TryMove_StaysOnWholeStepsWhenADisplayScaleMakesPixelsFractions(double pixel)
	{
		ScrubSession session = Create(start: 25.0, startX: 50.0);

		// A pixel of a screen at 125 or 150 percent is a fraction of a device-independent pixel, and every move lands between steps.
		for (int move = 1; move <= 40; move++)
		{
			_ = session.TryMove(50.0 + (move * pixel), Width, step: 1.0, sensitivity: 1.0);

			Assert.AreEqual(Math.Floor(session.Value), session.Value, $"move {move}");
		}

		Assert.IsGreaterThanOrEqualTo(25.0 + (40 * pixel) - 1.0, session.Value);
		Assert.IsLessThanOrEqualTo(25.0 + (40 * pixel), session.Value);
	}

	[TestMethod]
	public void TryMove_TakesAFractionalTravelAsTheWholeStepsItHolds()
	{
		ScrubSession session = Create(start: 25.0, startX: 50.0);

		_ = session.TryMove(54.8, Width, step: 1.0, sensitivity: 1.0);

		Assert.AreEqual(29.0, session.Value);
	}

	[TestMethod]
	public void TryMove_AddsUpFractionsOfAStepThatEachMoveLeaves()
	{
		ScrubSession session = Create(start: 10.0);

		for (int pixel = 1; pixel <= 12; pixel++)
			_ = session.TryMove(50.0 + pixel, Width, step: 1.0, sensitivity: 0.1);

		// Twelve pixels of a tenth of a step make one step and a fifth, so the value has moved one step.
		Assert.AreEqual(11.0, session.Value);
	}

	[TestMethod]
	public void TryMove_OfAFineScrubGoesOutAndBackToExactlyTheStartValue()
	{
		ScrubSession session = Create(start: 0.0, startX: 50.0, minimum: -10.0, maximum: 10.0);

		for (int pixel = 1; pixel <= 3; pixel++)
			_ = session.TryMove(50.0 + pixel, Width, step: 0.1, sensitivity: 1.0);

		Assert.AreEqual(0.3, session.Value);

		for (int pixel = 1; pixel <= 3; pixel++)
			_ = session.TryMove(53.0 - pixel, Width, step: 0.1, sensitivity: 1.0);

		Assert.AreEqual(0.0, session.Value);
	}

	[TestMethod]
	public void TryMove_OfAFineScrubOnAnIntegerFieldNeedsTenPixelsForOneUnit()
	{
		ScrubSession session = Create(start: 5.0, decimalPlaces: 0);

		for (int pixel = 1; pixel <= 9; pixel++)
			_ = session.TryMove(50.0 + pixel, Width, step: 0.1, sensitivity: 1.0);

		Assert.AreEqual(5.0, session.Value);

		_ = session.TryMove(60.0, Width, step: 0.1, sensitivity: 1.0);

		Assert.AreEqual(6.0, session.Value);
	}

	[TestMethod]
	public void TryMove_StopsAtALimitAndAnswersAReverseAtOnce()
	{
		ScrubSession session = Create(start: 95.0, startX: 10.0);

		_ = session.TryMove(30.0, Width, step: 1.0, sensitivity: 1.0);
		Assert.AreEqual(100.0, session.Value);

		// The pointer went 15 pixels past the limit, and the value still answers the first pixel back.
		_ = session.TryMove(29.0, Width, step: 1.0, sensitivity: 1.0);
		Assert.AreEqual(99.0, session.Value);
	}

	[TestMethod]
	public void TryMove_WithAWrapAroundLandsOnTheOtherLimitAsTheKeysDo()
	{
		ScrubSession session = Create(start: 357.0, startX: 10.0, wrapAround: true, minimum: 0.0, maximum: 359.0);

		_ = session.TryMove(12.0, Width, step: 1.0, sensitivity: 1.0);
		Assert.AreEqual(359.0, session.Value);

		_ = session.TryMove(13.0, Width, step: 1.0, sensitivity: 1.0);
		Assert.AreEqual(0.0, session.Value);

		_ = session.TryMove(14.0, Width, step: 1.0, sensitivity: 1.0);
		Assert.AreEqual(1.0, session.Value);

		_ = session.TryMove(12.0, Width, step: 1.0, sensitivity: 1.0);
		Assert.AreEqual(359.0, session.Value);
	}

	[TestMethod]
	public void TryMove_WithAWrapAroundKeepsALargeStepOnItsMultiplesAfterTheWrap()
	{
		ScrubSession session = Create(start: 345.0, startX: 10.0, wrapAround: true, minimum: 0.0, maximum: 359.0);

		List<double> seen = [];

		for (int pixel = 1; pixel <= 4; pixel++)
		{
			_ = session.TryMove(10.0 + pixel, Width, step: 15.0, sensitivity: 1.0);
			seen.Add(session.Value);
		}

		CollectionAssert.AreEqual(new[] { 0.0, 15.0, 30.0, 45.0 }, seen);
	}

	[TestMethod]
	public void TryMove_AsksForAWrapToTheOtherEdgeWhenThePointerReachesAnEdge()
	{
		ScrubSession session = Create();

		_ = session.TryMove(0.5, Width, step: 1.0, sensitivity: 1.0);
		Assert.AreEqual(Width - 2.0, session.WarpTarget);

		_ = session.TryMove(50.0, Width, step: 1.0, sensitivity: 1.0);
		Assert.IsNull(session.WarpTarget);

		_ = session.TryMove(Width - 0.5, Width, step: 1.0, sensitivity: 1.0);
		Assert.AreEqual(2.0, session.WarpTarget);
	}

	[TestMethod]
	public void TryMove_AsksForNoWrapInAFieldTooNarrowToHoldTheTwoInsets()
	{
		ScrubSession session = Create(startX: 2.0);

		_ = session.TryMove(0.0, extent: 4.0, step: 1.0, sensitivity: 1.0);

		Assert.IsNull(session.WarpTarget);
	}

	[TestMethod]
	public void ConfirmWarp_MeasuresTheNextMoveFromTheTargetAndNotFromTheJumpAcrossTheField()
	{
		ScrubSession session = Create(start: 50.0, startX: 5.0);

		_ = session.TryMove(0.5, Width, step: 1.0, sensitivity: 1.0);
		Assert.AreEqual(46.0, session.Value);

		session.ConfirmWarp(session.WarpTarget!.Value);

		Assert.IsNull(session.WarpTarget);

		// The cursor now stands at 98, so a move to 96 is two pixels to the left and not 95 to it.
		Assert.IsTrue(session.TryMove(96.0, Width, step: 1.0, sensitivity: 1.0));
		Assert.AreEqual(44.0, session.Value);
	}

	[TestMethod]
	public void ConfirmWarp_MakesTheSessionIgnoreAPositionReportedBeforeTheWrap()
	{
		ScrubSession session = Create(start: 50.0, startX: 5.0);

		_ = session.TryMove(0.5, Width, step: 1.0, sensitivity: 1.0);
		session.ConfirmWarp(session.WarpTarget!.Value);

		double before = session.Value;

		// An event that was queued before the wrap still reports the left side, and the cursor is on the right.
		Assert.IsFalse(session.TryMove(0.2, Width, step: 1.0, sensitivity: 1.0));
		Assert.IsFalse(session.TryMove(30.0, Width, step: 1.0, sensitivity: 1.0));
		Assert.AreEqual(before, session.Value);
		Assert.IsNull(session.WarpTarget);

		Assert.IsTrue(session.TryMove(97.0, Width, step: 1.0, sensitivity: 1.0));
		Assert.AreEqual(before - 1.0, session.Value);
	}

	[TestMethod]
	public void TryMove_WithoutAConfirmedWarpKeepsMeasuringFromThePointer()
	{
		ScrubSession session = Create(start: 50.0, startX: 5.0);

		_ = session.TryMove(0.5, Width, step: 1.0, sensitivity: 1.0);

		// The cursor could not be moved, so nothing is confirmed and the next position counts as it is.
		Assert.IsTrue(session.TryMove(-1.5, Width, step: 1.0, sensitivity: 1.0));
		Assert.AreEqual(44.0, session.Value);
	}

	[TestMethod]
	public void TryMove_AfterReleasingShift_DoesNotTurnTheLeftoverIntoTravelInTheOtherDirection()
	{
		ScrubSession session = Create(start: 50.0, startX: 50.0);

		// A pixel at 125 percent is 0.8 of a unit, and a coarse step of 10 holds 0.8 of itself after one move.
		_ = session.TryMove(50.8, Width, step: 10.0, sensitivity: 1.0);
		Assert.AreEqual(50.0, session.Value);

		// Shift is released, and the pointer goes back by the same distance, so the value must not rise.
		_ = session.TryMove(50.0, Width, step: 1.0, sensitivity: 1.0);

		Assert.AreEqual(50.0, session.Value);
	}

	[TestMethod]
	public void TryMove_AfterPressingControl_DoesNotTurnTheLeftoverIntoTravelInTheOtherDirection()
	{
		ScrubSession session = Create(start: 50.0, startX: 50.0);

		_ = session.TryMove(50.8, Width, step: 1.0, sensitivity: 1.0);
		Assert.AreEqual(50.0, session.Value);

		_ = session.TryMove(50.0, Width, step: 0.1, sensitivity: 1.0);

		Assert.AreEqual(50.0, session.Value);
	}

	[TestMethod]
	public void TryMove_AtALimitAt125Percent_AnswersAReverseWithinTheFirstStepOfTravel()
	{
		ScrubSession session = Create(start: 98.0, startX: 10.0);

		for (int move = 1; move <= 6; move++)
			_ = session.TryMove(10.0 + (move * 0.8), Width, step: 1.0, sensitivity: 1.0);

		Assert.AreEqual(100.0, session.Value);

		double x = 10.0 + (6 * 0.8);

		_ = session.TryMove(x - 0.8, Width, step: 1.0, sensitivity: 1.0);
		Assert.AreEqual(100.0, session.Value);

		_ = session.TryMove(x - 1.6, Width, step: 1.0, sensitivity: 1.0);
		Assert.AreEqual(99.0, session.Value);
	}

	[TestMethod]
	public void TryMove_DropsTheRestOfTheTravelWhenAMoveHoldsMoreStepsThanTheCap()
	{
		ScrubSession session = Create(start: 0.0, startX: 10.0, minimum: 0.0, maximum: 1e9);

		_ = session.TryMove(11.0, Width, step: 1.0, sensitivity: 1e6);
		Assert.AreEqual(10_000.0, session.Value);

		// What the cap left of the travel is gone, so a short move back is three steps back and not a long run forward.
		_ = session.TryMove(8.0, Width, step: 1.0, sensitivity: 1.0);

		Assert.AreEqual(9_997.0, session.Value);
	}

	[TestMethod]
	public void TryMove_WithAStepThatRoundsToNothing_MovesNothingAndNeverThrows()
	{
		ScrubSession session = Create(start: 5.0);

		Assert.IsTrue(session.TryMove(60.0, Width, step: 0.0, sensitivity: 1.0));
		Assert.IsTrue(session.TryMove(70.0, Width, step: double.NaN, sensitivity: 1.0));
		Assert.IsTrue(session.TryMove(80.0, Width, step: 1.0, sensitivity: double.PositiveInfinity));

		Assert.AreEqual(5.0, session.Value);
	}

	[TestMethod]
	public void ConfirmWarp_MeasuresTheNextMoveFromWhereTheCursorLandedWhenTheSystemClampedTheTarget()
	{
		ScrubSession session = Create(start: 50.0, startX: 5.0);

		_ = session.TryMove(0.5, Width, step: 1.0, sensitivity: 1.0);
		Assert.AreEqual(Width - 2.0, session.WarpTarget);

		// The target lay off the screen, so the cursor stands at 80 and not at 98.
		session.ConfirmWarp(landedX: 80.0);

		Assert.IsFalse(session.TryMove(10.0, Width, step: 1.0, sensitivity: 1.0));
		Assert.IsTrue(session.TryMove(78.0, Width, step: 1.0, sensitivity: 1.0));
		Assert.AreEqual(44.0, session.Value);
	}

	[TestMethod]
	public void ConfirmWarp_WithNothingToConfirmDoesNothing()
	{
		ScrubSession session = Create();

		session.ConfirmWarp(landedX: 98.0);

		Assert.IsTrue(session.TryMove(60.0, Width, step: 1.0, sensitivity: 1.0));
		Assert.AreEqual(20.0, session.Value);
	}
}
