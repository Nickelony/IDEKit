using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.Editor.Zoom;

/// <summary>How far and how fast the wheel zoom of an editor changes the font size.</summary>
/// <remarks>
/// Each size is checked when it is assigned, but the pair is not: a <see cref="MinFontSize"/> above
/// <see cref="MaxFontSize"/> pins a size that lies between the two, because <see cref="Zoom"/> moves it in neither
/// direction.
/// </remarks>
public sealed record WheelZoomOptions
{
	private double _minFontSize = 6.0;
	private double _maxFontSize = 72.0;
	private double _fontSizeStep = 1.0;

	/// <summary>
	/// The options of the editors that need no other bounds: steps of one point between 6 and 72 points.
	/// </summary>
	public static WheelZoomOptions Default { get; } = new();

	/// <summary>The smallest font size that a zoom reaches, in the units of the editor's font size.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned size is not finite or is not greater than zero.</exception>
	public double MinFontSize
	{
		get => _minFontSize;
		init => _minFontSize = NumericValidation.ValidateFinitePositive(value, nameof(MinFontSize));
	}

	/// <summary>The largest font size that a zoom reaches, in the units of the editor's font size.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned size is not finite or is not greater than zero.</exception>
	public double MaxFontSize
	{
		get => _maxFontSize;
		init => _maxFontSize = NumericValidation.ValidateFinitePositive(value, nameof(MaxFontSize));
	}

	/// <summary>How much one wheel notch changes the font size.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned step is not finite or is not greater than zero.</exception>
	/// <remarks>
	/// A step of zero or below would make the zoom do nothing, or move the wrong way into the bounds, so it is refused.
	/// </remarks>
	public double FontSizeStep
	{
		get => _fontSizeStep;
		init => _fontSizeStep = NumericValidation.ValidateFinitePositive(value, nameof(FontSizeStep));
	}

	/// <summary>Moves a font size by whole steps and keeps it between the bounds.</summary>
	/// <param name="fontSize">The current font size.</param>
	/// <param name="steps">The whole notches to zoom by: positive to zoom in, negative to zoom out.</param>
	/// <returns>The new font size.</returns>
	/// <remarks>
	/// A size outside the bounds never moves further out, and a zoom toward the bounds changes it by the step,
	/// so a size that a host set beyond them can come back one notch at a time. A <see cref="MinFontSize"/> above
	/// <see cref="MaxFontSize"/> pins a size that lies between the two.
	/// </remarks>
	public double Zoom(double fontSize, int steps)
	{
		double moved = fontSize + (steps * FontSizeStep);

		if (steps > 0)
			return Math.Max(fontSize, Math.Min(moved, MaxFontSize));

		return steps < 0 ? Math.Min(fontSize, Math.Max(moved, MinFontSize)) : fontSize;
	}
}
