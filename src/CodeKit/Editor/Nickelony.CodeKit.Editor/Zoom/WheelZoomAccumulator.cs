namespace Nickelony.CodeKit.Editor.Zoom;

/// <summary>
/// Turns the deltas of a mouse wheel into whole zoom steps, and keeps the part of a notch that a trackpad
/// has not finished.
/// </summary>
/// <remarks>
/// <para>
/// A wheel reports one notch as a fixed delta, and a trackpad reports many small ones, so a zoom that took a step
/// for every event would race. The accumulator adds the deltas up and returns a step for each whole notch, and the rest
/// waits for the next event.
/// </para>
/// <para>
/// A delta in the other direction than the waiting rest drops the rest, so a reversal
/// acts at once. The class is not thread-safe.
/// </para>
/// </remarks>
public sealed class WheelZoomAccumulator
{
	private readonly double _notchSize;

	private double _rest;

	/// <param name="notchSize">The delta of one wheel notch, which is the unit of the engine's wheel events.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="notchSize"/> is not a positive number.</exception>
	public WheelZoomAccumulator(double notchSize)
	{
		if (!(notchSize > 0.0) || double.IsInfinity(notchSize))
			throw new ArgumentOutOfRangeException(nameof(notchSize), notchSize, "The size of a wheel notch must be a positive, finite number.");

		_notchSize = notchSize;
	}

	/// <summary>Adds a wheel delta to the rest of the earlier ones.</summary>
	/// <param name="delta">
	/// The delta of the event; a positive delta is a turn away from the user, which zooms in.
	/// </param>
	/// <returns>
	/// The whole steps that the sum reaches: positive to zoom in, negative to zoom out, or zero while a notch
	/// is unfinished.
	/// </returns>
	/// <remarks>
	/// A delta that is not a finite number adds nothing.
	/// </remarks>
	public int Add(double delta)
	{
		if (!double.IsFinite(delta) || delta == 0.0)
			return 0;

		if (Math.Sign(delta) != Math.Sign(_rest))
			_rest = 0.0;

		_rest += delta;

		int steps = (int)Math.Truncate(_rest / _notchSize);

		_rest -= steps * _notchSize;

		return steps;
	}

	/// <summary>Drops the rest of an unfinished notch.</summary>
	public void Reset() => _rest = 0.0;
}
