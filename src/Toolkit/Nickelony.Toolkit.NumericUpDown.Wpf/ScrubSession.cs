namespace Nickelony.Toolkit.NumericUpDown.Wpf;

/// <summary>
/// One drag to scrub: the value that the pointer has reached, and where the cursor wraps to when it meets an edge of the field.
/// </summary>
/// <remarks>
/// <para>
/// A scrub is a run of discrete steps, which <see cref="NumericRules.Step"/> takes, so the value lands only where the keys can
/// put it: on whole steps of the step in use, rounded as a step rounds, stopping at a limit or going to the other limit with
/// a wrap-around. The pointer travels in device-independent pixels that a display scale makes fractions of, so the session keeps
/// the fraction of a step that a move leaves and adds it to the next move. The fraction is kept in steps and not in units of value,
/// so a change of the step in the middle of a drag, by a modifier key, never turns it into travel in the other direction.
/// </para>
/// <para>
/// A wrapped cursor leaves positions in flight that were reported before the wrap, on the side it left. The session
/// ignores a position on that side until one arrives on the side of the new position, so the jump across the field is
/// never counted as a drag.
/// </para>
/// </remarks>
internal sealed class ScrubSession
{
	private const double EdgeThreshold = 1.0;
	private const double EdgeInset = 2.0;

	// A move reports a few pixels, and a sensitivity of hundreds of steps for each pixel is no use, so a move never takes more steps than this.
	private const int MaxStepsPerMove = 10_000;

	private const double StepTolerance = 1e-9;

	private readonly double _minValue;
	private readonly double _maxValue;
	private readonly bool _wrapAround;
	private readonly int _decimalPlaces;

	private double _pendingSteps;
	private double _lastX;
	private double? _awaitedX;

	/// <param name="startValue">The value when the drag begins.</param>
	/// <param name="startX">The horizontal position of the pointer, in the coordinates of the field, when the drag begins.</param>
	/// <param name="minimum">The lowest value.</param>
	/// <param name="maximum">The highest value.</param>
	/// <param name="wrapAround">Whether a step past a limit lands on the other limit.</param>
	/// <param name="decimalPlaces">The decimal places that the value rounds to; negative for the places of the step.</param>
	internal ScrubSession(double startValue, double startX, double minimum, double maximum, bool wrapAround, int decimalPlaces)
	{
		_lastX = startX;
		_minValue = minimum;
		_maxValue = maximum;
		_wrapAround = wrapAround;
		_decimalPlaces = decimalPlaces;

		StartValue = startValue;
		Value = startValue;
	}

	/// <summary>The value when the drag began.</summary>
	internal double StartValue { get; }

	/// <summary>The value that the drag has reached.</summary>
	internal double Value { get; private set; }

	/// <summary>
	/// The horizontal position to put the cursor at, in the coordinates of the field, when the last accepted move reached
	/// an edge; <see langword="null"/> when it did not.
	/// </summary>
	internal double? WarpTarget { get; private set; }

	/// <summary>Moves the value by the whole steps that the pointer has travelled since the last accepted position.</summary>
	/// <param name="x">The horizontal position of the pointer, in the coordinates of the field.</param>
	/// <param name="extent">The width of the field.</param>
	/// <param name="step">The size of one step, which <see cref="NumericRules.ScrubStep"/> gives.</param>
	/// <param name="sensitivity">The factor that scales the travel: one pixel is this many steps.</param>
	/// <returns><see langword="false"/> when the position was reported before a wrap and is ignored.</returns>
	internal bool TryMove(double x, double extent, double step, double sensitivity)
	{
		WarpTarget = null;

		if (_awaitedX is double awaited)
		{
			if (IsStale(x, awaited, extent))
				return false;

			_awaitedX = null;
		}

		double grid = NumericRules.EffectiveStep(step, _decimalPlaces);

		// A step that rounds to nothing, or a travel that is no number, moves nothing, and a move must never throw.
		if (grid > 0.0 && double.IsFinite(grid))
		{
			_pendingSteps += (x - _lastX) * sensitivity * step / grid;

			TakeSteps(grid);
		}

		_lastX = x;

		// A field narrower than its two insets has no room to wrap in.
		if (extent <= EdgeInset * 2.0)
			return true;

		if (x <= EdgeThreshold)
			WarpTarget = extent - EdgeInset;
		else if (x >= extent - EdgeThreshold)
			WarpTarget = EdgeInset;

		return true;
	}

	/// <summary>
	/// Records where the cursor stands after a wrap, so the next positions measure from there and the ones reported before the wrap
	/// are ignored.
	/// </summary>
	/// <param name="landedX">
	/// The horizontal position of the cursor, in the coordinates of the field. It is <see cref="WarpTarget"/> unless the system put the
	/// cursor elsewhere, as it does for a target that lies off the screen.
	/// </param>
	/// <remarks>A cursor that could not be moved is not confirmed, and the drag goes on from where the pointer is.</remarks>
	internal void ConfirmWarp(double landedX)
	{
		if (WarpTarget is null)
			return;

		_lastX = landedX;
		_awaitedX = landedX;
		WarpTarget = null;
	}

	// Takes the whole steps out of the travel, which is kept in steps of the grid. A step is never finer than the grid of the decimal places,
	// so no step rounds back to the value, which would stand the drag still. A step that changes nothing is a limit. What is left of the
	// travel is dropped when it points past a limit that the value stands on, and when a move held more steps than the cap, so a reverse
	// answers at once at any display scale instead of paying back travel that never moved the value.
	private void TakeSteps(double grid)
	{
		double travel = _pendingSteps + Math.CopySign(StepTolerance, _pendingSteps);

		if (!double.IsFinite(travel))
		{
			_pendingSteps = 0.0;
			return;
		}

		double whole = Math.Truncate(travel);
		int count = (int)Math.Min(Math.Abs(whole), MaxStepsPerMove);
		int direction = Math.Sign(whole);

		for (int taken = 0; taken < count; taken++)
		{
			double next = NumericRules.Step(Value, direction * grid, _minValue, _maxValue, _wrapAround, _decimalPlaces);

			if (next == Value)
			{
				_pendingSteps = 0.0;
				return;
			}

			Value = next;
			_pendingSteps -= direction;
		}

		if (Math.Abs(whole) > MaxStepsPerMove || PointsPastALimit())
			_pendingSteps = 0.0;
	}

	private bool PointsPastALimit() =>
		!_wrapAround && ((_pendingSteps > 0.0 && Value >= _maxValue) || (_pendingSteps < 0.0 && Value <= _minValue));

	// A position is stale when it lies on the other half of the field than the one the cursor was moved to.
	private static bool IsStale(double current, double target, double extent) =>
		extent > 0.0 && (target <= extent * 0.5) != (current <= extent * 0.5);
}
