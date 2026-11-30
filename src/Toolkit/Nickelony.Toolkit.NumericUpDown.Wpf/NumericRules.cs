namespace Nickelony.Toolkit.NumericUpDown.Wpf;

/// <summary>
/// The value rules of the numeric field: rounding, the limits, the wrap-around, the size of a step and the notches of a
/// mouse wheel.
/// </summary>
/// <remarks>
/// The rules are plain functions of numbers, so the field and its tests share one definition and neither needs a window.
/// </remarks>
internal static class NumericRules
{
	/// <summary>The most decimal places that a value rounds to, which is what <see cref="Math.Round(double, int)"/> accepts.</summary>
	internal const int MaxDecimalPlaces = 15;

	/// <summary>The delta of one notch of a mouse wheel, as Windows reports it.</summary>
	internal const int WheelNotchDelta = 120;

	/// <summary>Rounds a value to a number of decimal places, halves away from zero; a negative count leaves the value as it is.</summary>
	/// <remarks>The result is never negative zero, which would be shown as <c>-0</c>.</remarks>
	internal static double Round(double value, int decimalPlaces)
	{
		double rounded = decimalPlaces < 0 ? value : Math.Round(value, decimalPlaces, MidpointRounding.AwayFromZero);

		return rounded == 0.0 ? 0.0 : rounded;
	}

	/// <summary>Keeps a value between the limits.</summary>
	internal static double Clamp(double value, double minimum, double maximum) => Math.Min(Math.Max(value, minimum), maximum);

	/// <summary>The value the field holds for a number: rounded to the decimal places, then kept between the limits.</summary>
	internal static double Normalize(double value, double minimum, double maximum, int decimalPlaces) =>
		Clamp(Round(value, decimalPlaces), minimum, maximum);

	/// <summary>
	/// The value after a discrete step, such as a key, a wheel notch or a spinner click.
	/// </summary>
	/// <remarks>
	/// Without a wrap-around the result stops at a limit. With one, a step past the maximum lands on the minimum and a
	/// step past the minimum lands on the maximum, and a range that holds no more than one value never wraps.
	/// </remarks>
	internal static double Step(double value, double delta, double minimum, double maximum, bool wrapAround, int decimalPlaces)
	{
		double next = Round(value + delta, decimalPlaces);

		if (!wrapAround || maximum <= minimum)
			return Clamp(next, minimum, maximum);

		if (next > maximum)
			return minimum;

		return next < minimum ? maximum : next;
	}

	/// <summary>
	/// Carries a number that lies outside the limits back in from the opposite limit, as an angle does when it goes
	/// past a full turn.
	/// </summary>
	/// <remarks>
	/// A scrub moves in steps smaller than the range, so the overshoot past one limit continues from the other:
	/// <c>11</c> in the range <c>0</c> to <c>10</c> becomes <c>1</c>. A range with no span, or one too wide to measure, clamps.
	/// </remarks>
	internal static double Wrap(double value, double minimum, double maximum)
	{
		double span = maximum - minimum;

		if (!double.IsFinite(span) || span <= 0.0)
			return Clamp(value, minimum, maximum);

		if (value >= minimum && value <= maximum)
			return value;

		double offset = (value - minimum) % span;

		return minimum + (offset < 0.0 ? offset + span : offset);
	}

	/// <summary>The size of a large step: the large increment, or ten small increments while it is not set.</summary>
	internal static double LargeStep(double increment, double largeIncrement) => largeIncrement > 0.0 ? largeIncrement : increment * 10.0;

	/// <summary>
	/// The change of value for each device-independent pixel of a scrub: a coarse drag moves by the large step, a fine one by a
	/// tenth of the increment, and the sensitivity scales either.
	/// </summary>
	/// <remarks>A drag that is both coarse and fine is coarse.</remarks>
	internal static double ScrubStepPerPixel(double increment, double largeIncrement, bool coarse, bool fine, double sensitivity)
	{
		double step = coarse ? LargeStep(increment, largeIncrement)
			: fine ? increment * 0.1
			: increment;

		return step * sensitivity;
	}

	/// <summary>
	/// Adds the delta of a wheel event to what earlier events left over and takes the whole notches out.
	/// </summary>
	/// <param name="pendingDelta">The delta that no whole notch has used yet; updated.</param>
	/// <param name="delta">The delta of the event; positive for a turn away from the user.</param>
	/// <returns>
	/// The number of notches, positive for a turn away from the user, which is <c>0</c> while the deltas of a smooth
	/// wheel have not added up to one.
	/// </returns>
	/// <remarks>A turn in the other direction drops what was left over.</remarks>
	internal static int TakeWheelNotches(ref double pendingDelta, int delta)
	{
		if (delta == 0)
			return 0;

		if (Math.Sign(pendingDelta) == -Math.Sign(delta))
			pendingDelta = 0.0;

		pendingDelta += delta;

		int notches = (int)(pendingDelta / WheelNotchDelta);

		pendingDelta -= notches * WheelNotchDelta;

		return notches;
	}
}
