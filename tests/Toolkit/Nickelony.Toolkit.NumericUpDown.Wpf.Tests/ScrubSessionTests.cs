namespace Nickelony.Toolkit.NumericUpDown.Wpf.Tests;

/// <summary>Verifies the arithmetic of a drag to scrub, with no window and no pointer.</summary>
[TestClass]
public sealed class ScrubSessionTests
{
	private const double Width = 100.0;

	private static ScrubSession Create(double start = 10.0, double startX = 50.0, bool wrapAround = false, int decimalPlaces = -1) =>
		new(start, startX, minimum: 0.0, maximum: 100.0, wrapAround, decimalPlaces);

	[TestMethod]
	public void TryMove_ChangesTheValueByTheStepForEachPixel()
	{
		ScrubSession session = Create();

		Assert.IsTrue(session.TryMove(60.0, Width, stepPerPixel: 1.0));
		Assert.AreEqual(20.0, session.Value);

		Assert.IsTrue(session.TryMove(55.0, Width, stepPerPixel: 2.0));
		Assert.AreEqual(10.0, session.Value);
		Assert.AreEqual(10.0, session.StartValue);
	}

	[TestMethod]
	public void TryMove_AppliesTheStepOfEachMoveSoAModifierMidDragOnlyAffectsWhatFollows()
	{
		ScrubSession session = Create();

		_ = session.TryMove(55.0, Width, stepPerPixel: 1.0);
		_ = session.TryMove(60.0, Width, stepPerPixel: 10.0);

		Assert.AreEqual(65.0, session.Value);
	}

	[TestMethod]
	public void TryMove_StopsAtALimitAndAnswersAReverseAtOnce()
	{
		ScrubSession session = Create(start: 95.0, startX: 10.0);

		_ = session.TryMove(30.0, Width, stepPerPixel: 1.0);
		Assert.AreEqual(100.0, session.Value);

		// The pointer went 15 pixels past the limit, and the value still answers the first pixel back.
		_ = session.TryMove(29.0, Width, stepPerPixel: 1.0);
		Assert.AreEqual(99.0, session.Value);
	}

	[TestMethod]
	public void TryMove_AddsUpFractionsOfAStepThatARoundedValueWouldLose()
	{
		ScrubSession session = Create(start: 10.0, decimalPlaces: 0);

		for (int pixel = 1; pixel <= 12; pixel++)
			_ = session.TryMove(50.0 + pixel, Width, stepPerPixel: 0.1);

		// Twelve pixels of a tenth each make 1.2, which a value rounded at each move would have kept at 10.
		Assert.AreEqual(11.0, session.Value);
	}

	[TestMethod]
	public void TryMove_CarriesOnFromTheOtherLimitWithAWrapAround()
	{
		ScrubSession session = Create(start: 95.0, startX: 10.0, wrapAround: true);

		_ = session.TryMove(20.0, Width, stepPerPixel: 1.0);
		Assert.AreEqual(5.0, session.Value);

		_ = session.TryMove(10.0, Width, stepPerPixel: 1.0);
		Assert.AreEqual(95.0, session.Value);
	}

	[TestMethod]
	public void TryMove_AsksForAWrapToTheOtherEdgeWhenThePointerReachesAnEdge()
	{
		ScrubSession session = Create();

		_ = session.TryMove(0.5, Width, stepPerPixel: 1.0);
		Assert.AreEqual(Width - 2.0, session.WarpTarget);

		_ = session.TryMove(50.0, Width, stepPerPixel: 1.0);
		Assert.IsNull(session.WarpTarget);

		_ = session.TryMove(Width - 0.5, Width, stepPerPixel: 1.0);
		Assert.AreEqual(2.0, session.WarpTarget);
	}

	[TestMethod]
	public void TryMove_AsksForNoWrapInAFieldTooNarrowToHoldTheTwoInsets()
	{
		ScrubSession session = Create(startX: 2.0);

		_ = session.TryMove(0.0, extent: 4.0, stepPerPixel: 1.0);

		Assert.IsNull(session.WarpTarget);
	}

	[TestMethod]
	public void ConfirmWarp_MeasuresTheNextMoveFromTheTargetAndNotFromTheJumpAcrossTheField()
	{
		ScrubSession session = Create(start: 50.0, startX: 5.0);

		_ = session.TryMove(0.5, Width, stepPerPixel: 1.0);
		Assert.AreEqual(45.5, session.Value);

		session.ConfirmWarp();

		Assert.IsNull(session.WarpTarget);

		// The cursor now stands at 98, so a move to 96 is two pixels to the left and not 95 to it.
		Assert.IsTrue(session.TryMove(96.0, Width, stepPerPixel: 1.0));
		Assert.AreEqual(43.5, session.Value);
	}

	[TestMethod]
	public void ConfirmWarp_MakesTheSessionIgnoreAPositionReportedBeforeTheWrap()
	{
		ScrubSession session = Create(start: 50.0, startX: 5.0);

		_ = session.TryMove(0.5, Width, stepPerPixel: 1.0);
		session.ConfirmWarp();

		double before = session.Value;

		// An event that was queued before the wrap still reports the left side, and the cursor is on the right.
		Assert.IsFalse(session.TryMove(0.2, Width, stepPerPixel: 1.0));
		Assert.IsFalse(session.TryMove(30.0, Width, stepPerPixel: 1.0));
		Assert.AreEqual(before, session.Value);
		Assert.IsNull(session.WarpTarget);

		Assert.IsTrue(session.TryMove(97.0, Width, stepPerPixel: 1.0));
		Assert.AreEqual(before - 1.0, session.Value);
	}

	[TestMethod]
	public void TryMove_WithoutAConfirmedWarpKeepsMeasuringFromThePointer()
	{
		ScrubSession session = Create(start: 50.0, startX: 5.0);

		_ = session.TryMove(0.5, Width, stepPerPixel: 1.0);

		// The cursor could not be moved, so nothing is confirmed and the next position counts as it is.
		Assert.IsTrue(session.TryMove(0.0, Width, stepPerPixel: 1.0));
		Assert.AreEqual(45.0, session.Value);
	}

	[TestMethod]
	public void ConfirmWarp_WithNothingToConfirmDoesNothing()
	{
		ScrubSession session = Create();

		session.ConfirmWarp();

		Assert.IsTrue(session.TryMove(60.0, Width, stepPerPixel: 1.0));
		Assert.AreEqual(20.0, session.Value);
	}
}
