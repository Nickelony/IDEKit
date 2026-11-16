namespace Nickelony.CodeKit.Editor.Zoom;

/// <summary>How far and how fast the wheel zoom of an editor changes the font size.</summary>
public sealed record WheelZoomOptions
{
	/// <summary>
	/// The options of the editors that need no other bounds: steps of one point between 6 and 72 points.
	/// </summary>
	public static WheelZoomOptions Default { get; } = new();

	/// <summary>The smallest font size that a zoom reaches, in the units of the editor's font size.</summary>
	public double MinFontSize { get; init; } = 6.0;

	/// <summary>The largest font size that a zoom reaches, in the units of the editor's font size.</summary>
	public double MaxFontSize { get; init; } = 72.0;

	/// <summary>How much one wheel notch changes the font size.</summary>
	public double FontSizeStep { get; init; } = 1.0;

	/// <summary>Moves a font size by whole steps and keeps it between the bounds.</summary>
	/// <param name="fontSize">The current font size.</param>
	/// <param name="steps">The whole notches to zoom by: positive to zoom in, negative to zoom out.</param>
	/// <returns>The new font size.</returns>
	/// <remarks>
	/// A size outside the bounds never moves further out, and a zoom toward the bounds changes it by the step,
	/// so a size that a host set beyond them can come back one notch at a time.
	/// </remarks>
	public double Zoom(double fontSize, int steps)
	{
		double moved = fontSize + (steps * FontSizeStep);

		if (steps > 0)
			return Math.Max(fontSize, Math.Min(moved, MaxFontSize));

		return steps < 0 ? Math.Min(fontSize, Math.Max(moved, MinFontSize)) : fontSize;
	}
}
