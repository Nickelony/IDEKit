namespace Nickelony.Toolkit.Windowing.Tests;

/// <summary>Verifies how saved window bounds are fitted to the screens that exist now.</summary>
[TestClass]
public sealed class WindowFitPlannerTests
{
	// A laptop panel with a taskbar below it, and a monitor to its right.
	private static readonly ScreenDescriptor s_primary = new(new WindowBounds(X: 0, Y: 0, Width: 1920, Height: 1040), IsPrimary: true);
	private static readonly ScreenDescriptor s_right = new(new WindowBounds(X: 1920, Y: 0, Width: 2560, Height: 1400));

	private static WindowFitPlan Plan(WindowBounds bounds, params ScreenDescriptor[] screens) =>
		WindowFitPlanner.Plan(new WindowFitRequest { Bounds = bounds, Screens = screens });

	[TestMethod]
	public void Plan_OfBoundsThatLieOnAScreen_KeepsThem()
	{
		WindowFitPlan plan = Plan(new WindowBounds(X: 100, Y: 80, Width: 800, Height: 600), s_primary, s_right);

		Assert.AreEqual(new WindowBounds(X: 100, Y: 80, Width: 800, Height: 600), plan.Bounds);
		Assert.AreEqual(0, plan.ScreenIndex);
		Assert.IsFalse(plan.WasAdjusted);
	}

	[TestMethod]
	public void Plan_OfBoundsOnTheSecondScreen_KeepsThemOnThatScreen()
	{
		WindowFitPlan plan = Plan(new WindowBounds(X: 2000, Y: 100, Width: 800, Height: 600), s_primary, s_right);

		Assert.AreEqual(1, plan.ScreenIndex);
		Assert.IsFalse(plan.WasAdjusted);
	}

	[TestMethod]
	public void Plan_OfBoundsThatHangOverTheRightEdge_MovesThemBackOntoTheScreen()
	{
		WindowFitPlan plan = Plan(new WindowBounds(X: 1500, Y: 900, Width: 800, Height: 600), s_primary);

		Assert.AreEqual(new WindowBounds(X: 1120, Y: 440, Width: 800, Height: 600), plan.Bounds);
		Assert.IsTrue(plan.WasAdjusted);
	}

	[TestMethod]
	public void Plan_OfBoundsOnAScreenThatIsGone_MovesThemToThePrimaryScreen()
	{
		// Saved on a monitor to the left of the primary screen, which is unplugged now.
		WindowFitPlan plan = Plan(new WindowBounds(X: -1800, Y: 100, Width: 800, Height: 600), s_right, s_primary);

		Assert.AreEqual(1, plan.ScreenIndex);
		Assert.AreEqual(new WindowBounds(X: 0, Y: 100, Width: 800, Height: 600), plan.Bounds);
		Assert.IsTrue(plan.WasAdjusted);
	}

	[TestMethod]
	public void Plan_OfBoundsThatOverlapTwoScreens_PicksTheScreenWithTheLargerOverlap()
	{
		WindowFitPlan plan = Plan(new WindowBounds(X: 1620, Y: 100, Width: 800, Height: 600), s_primary, s_right);

		Assert.AreEqual(1, plan.ScreenIndex, "500 of 800 pixels lie on the right screen.");
		Assert.AreEqual(new WindowBounds(X: 1920, Y: 100, Width: 800, Height: 600), plan.Bounds);
	}

	[TestMethod]
	public void Plan_OfAWindowLargerThanTheWorkingArea_ShrinksItToTheArea()
	{
		WindowFitPlan plan = Plan(new WindowBounds(X: -50, Y: -50, Width: 5000, Height: 3000), s_primary);
		Assert.AreEqual(new WindowBounds(X: 0, Y: 0, Width: 1920, Height: 1040), plan.Bounds);
	}

	[TestMethod]
	public void Plan_WithAMinimumLargerThanTheArea_KeepsTheMinimumAndStartsAtTheTopLeftCorner()
	{
		var request = new WindowFitRequest
		{
			Bounds = new WindowBounds(X: 500, Y: 500, Width: 400, Height: 300),
			Screens = [new ScreenDescriptor(new WindowBounds(X: 10, Y: 20, Width: 640, Height: 480), IsPrimary: true)],
			MinimumWidth = 800,
			MinimumHeight = 600,
		};

		WindowFitPlan plan = WindowFitPlanner.Plan(request);

		Assert.AreEqual(new WindowBounds(X: 10, Y: 20, Width: 800, Height: 600), plan.Bounds);
	}

	[TestMethod]
	public void Plan_WithABoundsSmallerThanTheMinimum_RaisesItToTheMinimum()
	{
		var request = new WindowFitRequest
		{
			Bounds = new WindowBounds(X: 100, Y: 100, Width: 200, Height: 100),
			Screens = [s_primary],
			MinimumWidth = 640,
			MinimumHeight = 480,
		};

		Assert.AreEqual(new WindowBounds(X: 100, Y: 100, Width: 640, Height: 480), WindowFitPlanner.Plan(request).Bounds);
	}

	[TestMethod]
	public void Plan_WithABoundsOfNoSizeBesideAScreen_PicksTheScreenUnderItsCorner()
	{
		WindowFitPlan plan = Plan(new WindowBounds(X: 3000, Y: 200, Width: 0, Height: 0), s_primary, s_right);
		Assert.AreEqual(1, plan.ScreenIndex);
	}

	[TestMethod]
	public void Plan_WhenNoScreenIsMarkedPrimaryAndNoneOverlaps_FallsBackToTheFirstScreen()
	{
		WindowFitPlan plan = Plan(
			new WindowBounds(X: -9000, Y: -9000, Width: 100, Height: 100),
			new ScreenDescriptor(new WindowBounds(X: 0, Y: 0, Width: 800, Height: 600)),
			s_right
		);

		Assert.AreEqual(0, plan.ScreenIndex);
		Assert.AreEqual(new WindowBounds(X: 0, Y: 0, Width: 100, Height: 100), plan.Bounds);
	}

	[TestMethod]
	public void Plan_WithAnOwnerToCenterOver_CentersTheWindowOverTheOwner()
	{
		var request = new WindowFitRequest
		{
			Bounds = new WindowBounds(X: 0, Y: 0, Width: 400, Height: 200),
			Screens = [s_primary, s_right],
			CenterOver = new WindowBounds(X: 2120, Y: 200, Width: 1000, Height: 800),
		};

		WindowFitPlan plan = WindowFitPlanner.Plan(request);

		Assert.AreEqual(new WindowBounds(X: 2420, Y: 500, Width: 400, Height: 200), plan.Bounds);
		Assert.AreEqual(1, plan.ScreenIndex);
	}

	[TestMethod]
	public void Plan_WithAnOwnerNearTheEdge_KeepsTheCenteredWindowOnTheScreen()
	{
		var request = new WindowFitRequest
		{
			Bounds = new WindowBounds(X: 0, Y: 0, Width: 900, Height: 700),
			Screens = [s_primary],
			CenterOver = new WindowBounds(X: 1500, Y: 800, Width: 400, Height: 200),
		};

		WindowFitPlan plan = WindowFitPlanner.Plan(request);

		Assert.AreEqual(new WindowBounds(X: 1020, Y: 340, Width: 900, Height: 700), plan.Bounds);
	}

	[TestMethod]
	public void Plan_WithoutAScreen_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => WindowFitPlanner.Plan(new WindowFitRequest { Bounds = default, Screens = [] }));

	[TestMethod]
	public void Plan_WithoutARequestOrItsScreens_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => WindowFitPlanner.Plan(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => WindowFitPlanner.Plan(new WindowFitRequest { Bounds = default, Screens = null! }));
	}

	[TestMethod]
	public void Plan_OfAWindowWhoseEdgesOverflowAnInt_DoesNotWrapAround()
	{
		WindowFitPlan plan = Plan(new WindowBounds(X: int.MaxValue - 10, Y: int.MaxValue - 10, Width: 100, Height: 100), s_primary);

		Assert.AreEqual(0, plan.ScreenIndex);
		Assert.IsTrue(plan.Bounds.X >= 0 && plan.Bounds.Right <= 1920);
	}
}
