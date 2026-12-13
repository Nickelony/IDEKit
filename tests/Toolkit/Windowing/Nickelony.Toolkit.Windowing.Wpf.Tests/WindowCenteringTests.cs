namespace Nickelony.Toolkit.Windowing.Wpf.Tests;

/// <summary>
/// Verifies the passes that center a window on its target against a window that Windows resizes when it moves to a monitor of another scale,
/// which a real window cannot show in a test process that is not per-monitor DPI aware.
/// </summary>
[TestClass]
public sealed class WindowCenteringTests
{
	private static readonly ScreenDescriptor s_screen = new(new WindowBounds(X: -2560, Y: 476, Width: 2560, Height: 1528), IsPrimary: false);

	[TestMethod]
	[DataRow(1.0)]
	[DataRow(1.5)]
	[DataRow(2.0)]
	public void AWindowThatWindowsResizesOnTheWayToAnotherMonitor_IsCenteredAgainWithTheSizeItHasThere(double scale)
	{
		// The owner sits on a monitor whose scale differs from the one the window comes from, so the first move centers the old size.
		var target = new WindowBounds(X: -2200, Y: 600, Width: 1536, Height: 916);
		var placement = new FakePlacement(target, new WindowBounds(X: 100, Y: 100, Width: 336, Height: 219), scaleAfterFirstMove: scale);

		Assert.IsTrue(WindowExtensions.TryCenterOver(placement));

		WindowBounds frame = placement.GetFrame();

		Assert.AreEqual(target.X + (target.Width / 2.0), frame.X + (frame.Width / 2.0), delta: 1.0, "Horizontal center of the frame.");
		Assert.AreEqual(target.Y + (target.Height / 2.0), frame.Y + (frame.Height / 2.0), delta: 1.0, "Vertical center of the frame.");
		Assert.IsLessThanOrEqualTo(2, placement.Moves, "The move and the move for the new size.");
	}

	[TestMethod]
	public void AWindowWithoutATarget_IsNotMoved()
	{
		var placement = new FakePlacement(target: null, new WindowBounds(X: 100, Y: 100, Width: 336, Height: 219), scaleAfterFirstMove: 1.0);

		Assert.IsFalse(WindowExtensions.TryCenterOver(placement));
		Assert.AreEqual(0, placement.Moves);
	}

	[TestMethod]
	public void ATargetThatGoesAfterTheFirstMove_StopsTheWork_AndKeepsWhatWasCentered()
	{
		var target = new WindowBounds(X: -2200, Y: 600, Width: 1536, Height: 916);
		var placement = new FakePlacement(target, new WindowBounds(X: 100, Y: 100, Width: 336, Height: 219), scaleAfterFirstMove: 1.5) { TargetLostAfterMoves = 1 };

		Assert.IsTrue(WindowExtensions.TryCenterOver(placement), "The window was centered once, which counts.");
		Assert.AreEqual(1, placement.Moves);
	}

	[TestMethod]
	public void AWindowThatKeepsChangingItsSize_IsCenteredInAFewPassesOnly()
	{
		var placement = new FakePlacement(
			new WindowBounds(X: -2200, Y: 600, Width: 1536, Height: 916),
			new WindowBounds(X: 100, Y: 100, Width: 336, Height: 219),
			scaleAfterFirstMove: 1.0
		)
		{
			ResizesOnEveryMove = true,
		};

		Assert.IsTrue(WindowExtensions.TryCenterOver(placement));
		Assert.IsLessThanOrEqualTo(3, placement.Moves);
	}

	/// <summary>A window with the system frame, whose rectangle counts invisible resize borders on three edges, and whose size changes with the scale.</summary>
	private sealed class FakePlacement(WindowBounds? target, WindowBounds bounds, double scaleAfterFirstMove) : IWindowPlacement
	{
		private const int InvisibleBorder = 7;

		private WindowBounds _bounds = bounds;

		public int Moves { get; private set; }

		public bool ResizesOnEveryMove { get; init; }

		public int? TargetLostAfterMoves { get; init; }

		public WindowBounds? GetTarget() => TargetLostAfterMoves is { } lost && Moves >= lost ? null : target;

		public WindowBounds GetBounds() => _bounds;

		public WindowBounds GetFrame() =>
			new(
				X: _bounds.X + InvisibleBorder,
				Y: _bounds.Y,
				Width: _bounds.Width - (2 * InvisibleBorder),
				Height: _bounds.Height - InvisibleBorder
			);

		public WindowFitPlan Fit(WindowBounds wanted, WindowBounds centerOver)
		{
			WindowFitPlan plan = WindowFitPlanner.Plan(
				new WindowFitRequest
				{
					Bounds = wanted,
					Screens = [s_screen],
					CenterOver = centerOver,
				}
			);

			Moves++;

			// The first move takes the window to the monitor of the owner, where Windows resizes it to the scale there and keeps its corner.
			double scale = ResizesOnEveryMove || Moves == 1 ? scaleAfterFirstMove : 1.0;
			double growth = ResizesOnEveryMove ? 1.1 : 1.0;

			_bounds = new WindowBounds(
				plan.Bounds.X,
				plan.Bounds.Y,
				(int)Math.Round(plan.Bounds.Width * scale * growth),
				(int)Math.Round(plan.Bounds.Height * scale * growth)
			);

			return plan;
		}
	}
}
