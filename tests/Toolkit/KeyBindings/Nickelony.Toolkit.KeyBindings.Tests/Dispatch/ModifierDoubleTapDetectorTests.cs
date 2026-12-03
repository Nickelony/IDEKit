namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Pins what counts as the double tap of a modifier: two clean taps of one modifier, quick enough, with no other input
/// between them.
/// </summary>
[TestClass]
public sealed class ModifierDoubleTapDetectorTests
{
	private static readonly KeyStroke s_doubleShift = new(KeyCode.ShiftDoubleTap, KeyModifiers.None);

	private static (ModifierDoubleTapDetector Detector, FakeTimeProvider Clock) Create(TimeSpan? maxTapInterval = null)
	{
		var clock = new FakeTimeProvider();
		return (new ModifierDoubleTapDetector(maxTapInterval, clock), clock);
	}

	private static KeyStroke? Tap(ModifierDoubleTapDetector detector, KeyModifiers modifier)
	{
		detector.HandleModifierDown(modifier);
		return detector.HandleModifierUp(modifier);
	}

	[TestMethod]
	public void TwoQuickTapsOfOneModifier_AreADoubleTapOfIt()
	{
		(ModifierDoubleTapDetector detector, FakeTimeProvider clock) = Create();

		Assert.IsNull(Tap(detector, KeyModifiers.Shift));

		clock.Advance(TimeSpan.FromMilliseconds(200));

		Assert.AreEqual(s_doubleShift, Tap(detector, KeyModifiers.Shift));
	}

	[TestMethod]
	[DataRow(KeyModifiers.Shift, KeyCode.ShiftDoubleTap)]
	[DataRow(KeyModifiers.Control, KeyCode.ControlDoubleTap)]
	[DataRow(KeyModifiers.Alt, KeyCode.AltDoubleTap)]
	[DataRow(KeyModifiers.Meta, KeyCode.MetaDoubleTap)]
	public void EachModifier_HasItsOwnDoubleTap(KeyModifiers modifier, KeyCode expected)
	{
		(ModifierDoubleTapDetector detector, _) = Create();

		Tap(detector, modifier);

		Assert.AreEqual(new KeyStroke(expected, KeyModifiers.None), Tap(detector, modifier));
	}

	[TestMethod]
	public void ATapAfterTheMaxTapInterval_IsTheFirstTapOfANewPair()
	{
		(ModifierDoubleTapDetector detector, FakeTimeProvider clock) = Create(TimeSpan.FromMilliseconds(300));

		Tap(detector, KeyModifiers.Shift);
		clock.Advance(TimeSpan.FromMilliseconds(301));

		Assert.IsNull(Tap(detector, KeyModifiers.Shift));

		clock.Advance(TimeSpan.FromMilliseconds(100));

		Assert.AreEqual(s_doubleShift, Tap(detector, KeyModifiers.Shift));
	}

	[TestMethod]
	public void ATapExactlyAtTheEndOfTheMaxTapInterval_StillCounts()
	{
		(ModifierDoubleTapDetector detector, FakeTimeProvider clock) = Create(TimeSpan.FromMilliseconds(300));

		Tap(detector, KeyModifiers.Shift);
		clock.Advance(TimeSpan.FromMilliseconds(300));

		Assert.AreEqual(s_doubleShift, Tap(detector, KeyModifiers.Shift));
	}

	[TestMethod]
	public void AThirdTap_StartsAPairAgain()
	{
		(ModifierDoubleTapDetector detector, _) = Create();

		Tap(detector, KeyModifiers.Shift);
		Tap(detector, KeyModifiers.Shift);

		Assert.IsNull(Tap(detector, KeyModifiers.Shift));
		Assert.AreEqual(s_doubleShift, Tap(detector, KeyModifiers.Shift));
	}

	[TestMethod]
	public void ATapOfAnotherModifierBetweenTheTaps_BreaksThePair()
	{
		(ModifierDoubleTapDetector detector, _) = Create();

		Tap(detector, KeyModifiers.Shift);
		Tap(detector, KeyModifiers.Control);

		Assert.IsNull(Tap(detector, KeyModifiers.Shift));
	}

	[TestMethod]
	public void AKeyPressedBetweenTheTaps_BreaksThePair()
	{
		(ModifierDoubleTapDetector detector, _) = Create();

		Tap(detector, KeyModifiers.Shift);
		detector.HandleOtherInput();

		Assert.IsNull(Tap(detector, KeyModifiers.Shift));
	}

	[TestMethod]
	public void AModifierUsedWithAnotherKey_IsNoTap()
	{
		(ModifierDoubleTapDetector detector, _) = Create();

		// Shift+A, then a clean tap: the used press does not count, so one clean tap is only the first of a pair.
		detector.HandleModifierDown(KeyModifiers.Shift);
		detector.HandleOtherInput();

		Assert.IsNull(detector.HandleModifierUp(KeyModifiers.Shift));
		Assert.IsNull(Tap(detector, KeyModifiers.Shift));
	}

	[TestMethod]
	public void AClickWhileAModifierIsHeld_UsesIt()
	{
		(ModifierDoubleTapDetector detector, _) = Create();

		Tap(detector, KeyModifiers.Shift);

		detector.HandleModifierDown(KeyModifiers.Shift);
		detector.HandleOtherInput();

		Assert.IsNull(detector.HandleModifierUp(KeyModifiers.Shift));
	}

	[TestMethod]
	public void TwoModifiersHeldTogether_AreNoTapOfEither()
	{
		(ModifierDoubleTapDetector detector, _) = Create();

		detector.HandleModifierDown(KeyModifiers.Control);
		detector.HandleModifierDown(KeyModifiers.Shift);

		Assert.IsNull(detector.HandleModifierUp(KeyModifiers.Shift));
		Assert.IsNull(detector.HandleModifierUp(KeyModifiers.Control));
		Assert.IsNull(Tap(detector, KeyModifiers.Shift), "The used press left no first tap behind.");
	}

	[TestMethod]
	public void TheRepeatOfAHeldModifier_ChangesNothing()
	{
		(ModifierDoubleTapDetector detector, _) = Create();

		detector.HandleModifierDown(KeyModifiers.Shift);
		detector.HandleModifierDown(KeyModifiers.Shift);
		detector.HandleModifierDown(KeyModifiers.Shift);

		Assert.IsNull(detector.HandleModifierUp(KeyModifiers.Shift));
		Assert.AreEqual(s_doubleShift, Tap(detector, KeyModifiers.Shift));
	}

	[TestMethod]
	public void AReleaseWithNoPress_IsIgnored()
	{
		(ModifierDoubleTapDetector detector, _) = Create();

		Assert.IsNull(detector.HandleModifierUp(KeyModifiers.Shift));
		Assert.IsNull(Tap(detector, KeyModifiers.Shift));
	}

	[TestMethod]
	public void HandleOtherInput_WithNoModifierHeld_OnlyEndsTheTapInProgress()
	{
		(ModifierDoubleTapDetector detector, _) = Create();

		detector.HandleOtherInput();

		Assert.IsNull(Tap(detector, KeyModifiers.Shift));
		Assert.AreEqual(s_doubleShift, Tap(detector, KeyModifiers.Shift));
	}

	[TestMethod]
	public void TheDefaultMaxTapInterval_IsHalfASecond()
	{
		Assert.AreEqual(TimeSpan.FromMilliseconds(500), ModifierDoubleTapDetector.DefaultMaxTapInterval);
		Assert.AreEqual(ModifierDoubleTapDetector.DefaultMaxTapInterval, new ModifierDoubleTapDetector().MaxTapInterval);
	}

	[TestMethod]
	public void TheConstructor_RefusesAMaxTapIntervalThatIsNotLongerThanZero()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ModifierDoubleTapDetector(TimeSpan.Zero));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ModifierDoubleTapDetector(TimeSpan.FromMilliseconds(-1)));
	}

	[TestMethod]
	[DataRow(KeyModifiers.None)]
	[DataRow(KeyModifiers.Shift | KeyModifiers.Alt)]
	[DataRow((KeyModifiers)64)]
	public void TheMembers_RefuseAValueThatIsNotExactlyOneModifier(KeyModifiers modifier)
	{
		(ModifierDoubleTapDetector detector, _) = Create();

		Assert.ThrowsExactly<ArgumentException>(() => detector.HandleModifierDown(modifier));
		Assert.ThrowsExactly<ArgumentException>(() => detector.HandleModifierUp(modifier));
	}

	[TestMethod]
	public void AReleaseTheWindowNeverSaw_LeavesNoModifierStuckOnceTheHeldModifiersAreReported()
	{
		(ModifierDoubleTapDetector detector, _) = Create();

		// Control goes down and a popup takes the keyboard, so the release never arrives.
		detector.HandleModifierDown(KeyModifiers.Control);

		detector.HandleHeldModifiers(KeyModifiers.None);

		Assert.IsNull(Tap(detector, KeyModifiers.Shift));
		Assert.AreEqual(s_doubleShift, Tap(detector, KeyModifiers.Shift));
	}

	[TestMethod]
	public void AModifierStillReportedAsHeld_StaysTracked()
	{
		(ModifierDoubleTapDetector detector, _) = Create();

		detector.HandleModifierDown(KeyModifiers.Control);
		detector.HandleHeldModifiers(KeyModifiers.Control);
		detector.HandleModifierDown(KeyModifiers.Shift);

		Assert.IsNull(detector.HandleModifierUp(KeyModifiers.Shift), "Shift went down beside Control, so it is part of a combination.");
	}

	[TestMethod]
	public void HandleHeldModifiers_BitsOutsideTheDefinedModifiers_Throw()
	{
		(ModifierDoubleTapDetector detector, _) = Create();
		Assert.ThrowsExactly<ArgumentException>(() => detector.HandleHeldModifiers((KeyModifiers)64));
	}
}
