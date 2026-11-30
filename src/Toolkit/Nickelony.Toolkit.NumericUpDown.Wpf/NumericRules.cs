using System.Globalization;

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

	/// <summary>The smallest increment, which is one unit of the last place that a number rounds to.</summary>
	internal const double MinIncrement = 1e-15;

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
	/// The number of decimal places that the shortest text of a number needs, at most <see cref="MaxDecimalPlaces"/>.
	/// </summary>
	/// <remarks>
	/// The text of a number that holds binary noise, such as <c>0.30000000000000004</c>, needs more places than the cap, so the
	/// cap is what removes the noise.
	/// </remarks>
	internal static int DecimalsOf(double value)
	{
		string text = Math.Abs(value).ToString("R", CultureInfo.InvariantCulture);
		int exponent = 0;
		int exponentMark = text.IndexOf('E', StringComparison.Ordinal);

		if (exponentMark >= 0)
		{
			exponent = int.Parse(text[(exponentMark + 1)..], CultureInfo.InvariantCulture);
			text = text[..exponentMark];
		}

		int point = text.IndexOf('.', StringComparison.Ordinal);
		int decimals = point < 0 ? 0 : text.Length - point - 1;

		return Math.Clamp(decimals - exponent, 0, MaxDecimalPlaces);
	}

	/// <summary>
	/// The value after a discrete step, such as a key, a wheel notch, a spinner click or one step of a scrub.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Without a wrap-around the result stops at a limit. With one, a step past the maximum lands on the minimum and a
	/// step past the minimum lands on the maximum, and a range that holds no more than one value never wraps.
	/// </para>
	/// <para>
	/// While the decimal places are negative, the result is rounded to the places of the step and of the value, so a step of
	/// <c>0.1</c> ten times reaches <c>1</c> and not <c>0.9999999999999999</c>, and a value that already has more places
	/// keeps them.
	/// </para>
	/// </remarks>
	internal static double Step(double value, double delta, double minimum, double maximum, bool wrapAround, int decimalPlaces)
	{
		int places = decimalPlaces >= 0 ? decimalPlaces : Math.Max(DecimalsOf(delta), DecimalsOf(value));
		double next = Round(value + delta, places);

		if (!wrapAround || maximum <= minimum)
			return Clamp(next, minimum, maximum);

		if (next > maximum)
			return minimum;

		return next < minimum ? maximum : next;
	}

	/// <summary>
	/// The step that a key, a wheel notch, a spinner click or a scrub takes: the step, but never finer than the grid of the decimal places,
	/// and rounded to that grid.
	/// </summary>
	/// <remarks>
	/// A step finer than the grid rounds back to the value, so a key would stand still, and a step off the grid would move by a different
	/// amount from each value. With negative decimal places the grid is not limited, and the step is the step.
	/// </remarks>
	internal static double EffectiveStep(double step, int decimalPlaces) =>
		decimalPlaces < 0 ? step : Round(Math.Max(step, Math.Pow(10.0, -decimalPlaces)), decimalPlaces);

	/// <summary>The size of a large step: the large increment, or ten small increments while it is not set.</summary>
	internal static double LargeStep(double increment, double largeIncrement) =>
		largeIncrement > 0.0 ? largeIncrement : Round(increment * 10.0, Math.Max(0, DecimalsOf(increment) - 1));

	/// <summary>The size of a fine step, which a scrub takes: a tenth of the increment.</summary>
	internal static double FineStep(double increment)
	{
		double fine = increment * 0.1;
		double rounded = Round(fine, Math.Min(MaxDecimalPlaces, DecimalsOf(increment) + 1));

		// A tenth of the smallest increment has no place left to be rounded to.
		return rounded > 0.0 ? rounded : fine;
	}

	/// <summary>
	/// The size of the step that a scrub moves by: the large step for a coarse drag, the fine step for a fine one, and the increment
	/// otherwise.
	/// </summary>
	/// <remarks>A drag that is both coarse and fine is coarse.</remarks>
	internal static double ScrubStep(double increment, double largeIncrement, bool coarse, bool fine) =>
		coarse ? LargeStep(increment, largeIncrement)
		: fine ? FineStep(increment)
		: increment;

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
