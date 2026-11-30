namespace Nickelony.Toolkit.NumericUpDown.Wpf;

/// <summary>
/// One drag to scrub: the value that the pointer has reached, and where the cursor wraps to when it meets an edge of the field.
/// </summary>
/// <remarks>
/// <para>
/// The session keeps the exact, unrounded value, so a slow drag adds up fractions of a step that a rounded value would
/// lose. Without a wrap-around the exact value stops at a limit, so reversing the drag answers at once. With one, it carries
/// on from the opposite limit (see <see cref="NumericRules.Wrap"/>).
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

	private readonly double _minValue;
	private readonly double _maxValue;
	private readonly bool _wrapAround;
	private readonly int _decimalPlaces;

	private double _exact;
	private double _lastX;
	private double? _awaitedX;

	/// <param name="startValue">The value when the drag begins.</param>
	/// <param name="startX">The horizontal position of the pointer, in the coordinates of the field, when the drag begins.</param>
	/// <param name="minimum">The lowest value.</param>
	/// <param name="maximum">The highest value.</param>
	/// <param name="wrapAround">Whether the value carries on from the opposite limit.</param>
	/// <param name="decimalPlaces">The decimal places that the value rounds to; negative for no rounding.</param>
	internal ScrubSession(double startValue, double startX, double minimum, double maximum, bool wrapAround, int decimalPlaces)
	{
		_exact = startValue;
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

	/// <summary>The value that the drag has reached, rounded and kept between the limits.</summary>
	internal double Value { get; private set; }

	/// <summary>
	/// The horizontal position to put the cursor at, in the coordinates of the field, when the last accepted move reached
	/// an edge; <see langword="null"/> when it did not.
	/// </summary>
	internal double? WarpTarget { get; private set; }

	/// <summary>Moves the value by the distance the pointer has travelled since the last accepted position.</summary>
	/// <param name="x">The horizontal position of the pointer, in the coordinates of the field.</param>
	/// <param name="extent">The width of the field.</param>
	/// <param name="stepPerPixel">The change of value for each pixel of travel; see <see cref="NumericRules.ScrubStepPerPixel"/>.</param>
	/// <returns><see langword="false"/> when the position was reported before a wrap and is ignored.</returns>
	internal bool TryMove(double x, double extent, double stepPerPixel)
	{
		WarpTarget = null;

		if (_awaitedX is double awaited)
		{
			if (IsStale(x, awaited, extent))
				return false;

			_awaitedX = null;
		}

		_exact += (x - _lastX) * stepPerPixel;
		_exact = _wrapAround ? NumericRules.Wrap(_exact, _minValue, _maxValue) : NumericRules.Clamp(_exact, _minValue, _maxValue);

		Value = NumericRules.Normalize(_exact, _minValue, _maxValue, _decimalPlaces);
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

	// A position is stale when it lies on the other half of the field than the one the cursor was moved to.
	private static bool IsStale(double current, double target, double extent) =>
		extent > 0.0 && (target <= extent * 0.5) != (current <= extent * 0.5);
}
