namespace Nickelony.Toolkit.NumericUpDown.Wpf;

/// <summary>
/// One drag to scrub: the value that the pointer has reached, and where the cursor wraps to when it meets an edge of the field.
/// </summary>
/// <remarks>
/// <para>
/// A scrub is a run of discrete steps, which <see cref="NumericRules.Step"/> takes, so the value lands only where the keys can
/// put it: on whole steps of the step in use, rounded as a step rounds, stopping at a limit or going to the other limit with
/// a wrap-around. The pointer travels in device-independent pixels that a display scale makes fractions of, so the session keeps
/// the fraction of a step that a move leaves and adds it to the next move.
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

	private double _pendingValue;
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

		_pendingValue += (x - _lastX) * sensitivity * step;
		_lastX = x;

		TakeSteps(step);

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
	/// Records that the cursor now stands at <see cref="WarpTarget"/>, so the next positions measure from there and the
	/// ones reported before the wrap are ignored.
	/// </summary>
	/// <remarks>A cursor that could not be moved is not confirmed, and the drag goes on from where the pointer is.</remarks>
	internal void ConfirmWarp()
	{
		if (WarpTarget is not double target)
			return;

		_lastX = target;
		_awaitedX = target;
		WarpTarget = null;
	}

	// Takes the whole steps out of the travel, which is kept in units of value. A step is never finer than the grid of the decimal places and is
	// rounded to that grid, so every value the drag reaches is on it and no step rounds back to the value, which would stand the drag still. A
	// step that changes nothing is a limit, and what is left of the travel is dropped, so a reverse answers at once instead of paying back the
	// travel past the limit.
	private void TakeSteps(double step)
	{
		double grid = _decimalPlaces >= 0 ? NumericRules.Round(Math.Max(step, Math.Pow(10.0, -_decimalPlaces)), _decimalPlaces) : step;

		// The sum of many small moves lands a hair under a whole step, and the tolerance gives that step to the move that completes it.
		double steps = _pendingValue / grid;
		int whole = (int)Math.Clamp(Math.Truncate(steps + Math.CopySign(StepTolerance, steps)), -MaxStepsPerMove, MaxStepsPerMove);
		int direction = Math.Sign(whole);

		for (int taken = 0; taken < Math.Abs(whole); taken++)
		{
			double next = NumericRules.Step(Value, direction * grid, _minValue, _maxValue, _wrapAround, _decimalPlaces);

			if (next == Value)
			{
				_pendingValue = 0.0;
				return;
			}

			Value = next;
			_pendingValue -= direction * grid;
		}
	}

	// A position is stale when it lies on the other half of the field than the one the cursor was moved to.
	private static bool IsStale(double current, double target, double extent) =>
		extent > 0.0 && (target <= extent * 0.5) != (current <= extent * 0.5);
}
