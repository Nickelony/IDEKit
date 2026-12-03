namespace Nickelony.Toolkit.ColorSpaces;

/// <summary>
/// Describes a color by its red, green, blue and alpha channels as numbers, independent of any UI toolkit.
/// </summary>
/// <remarks>
/// <para>
/// A channel of an ordinary color is between <c>0</c> and <c>1</c>, and the alpha
/// channel runs from <c>0</c>, fully transparent, to <c>1</c>, fully opaque. A high-dynamic-range color has a color
/// channel above <c>1</c>; <see cref="SplitIntensity"/> takes that excess out as an intensity.
/// </para>
/// <para>
/// The default value is transparent black. The conversions to <see cref="HsvColor"/> and <see cref="HslColor"/> take
/// the hue to report for a color that has none, so an editor that holds its color as hue, saturation and value keeps
/// the hue of a gray.
/// </para>
/// </remarks>
public readonly record struct RgbColor(double Red, double Green, double Blue, double Alpha = 1.0)
{
	/// <summary>Creates the color of an 8-bit color, with each channel divided by 255.</summary>
	/// <param name="color">The 8-bit color.</param>
	public static RgbColor FromArgb(ArgbColor color) =>
		new(Red: color.R / 255.0, Green: color.G / 255.0, Blue: color.B / 255.0, Alpha: color.A / 255.0);

	/// <summary>
	/// Converts the color to 8 bits for each channel, clamping a channel to <c>0</c> to <c>1</c> and rounding
	/// to the nearest value.
	/// </summary>
	/// <returns>The 8-bit color; a high-dynamic-range channel clamps to <c>255</c>.</returns>
	public ArgbColor ToArgb() => new(A: ToByte(Alpha), R: ToByte(Red), G: ToByte(Green), B: ToByte(Blue));

	/// <summary>Splits the part of the color that is above <c>1</c> off as an intensity.</summary>
	/// <param name="intensity">The largest color channel when it exceeds <c>1</c>, and <c>1</c> otherwise.</param>
	/// <returns>
	/// The color divided by the intensity, whose largest color channel is at most <c>1</c>; the alpha channel
	/// is unchanged.
	/// </returns>
	public RgbColor SplitIntensity(out double intensity)
	{
		double largest = Math.Max(Red, Math.Max(Green, Blue));

		intensity = double.IsNaN(largest) || largest < 1.0 ? 1.0 : largest;

		return new RgbColor(Red: Red / intensity, Green: Green / intensity, Blue: Blue / intensity, Alpha);
	}

	/// <summary>Multiplies the color channels by an intensity, which undoes <see cref="SplitIntensity"/>.</summary>
	/// <param name="intensity">The factor for the red, green and blue channels.</param>
	/// <returns>The scaled color; the alpha channel is unchanged.</returns>
	public RgbColor ApplyIntensity(double intensity) => new(Red: Red * intensity, Green: Green * intensity, Blue: Blue * intensity, Alpha);

	/// <summary>Converts the color to hue, saturation and value.</summary>
	/// <param name="achromaticHue">
	/// The hue, in degrees, to report when the color is a gray or black and has none.
	/// </param>
	/// <returns>The color in HSV; its hue is between <c>0</c>, inclusive, and <c>360</c>, exclusive.</returns>
	public HsvColor ToHsv(double achromaticHue = 0.0)
	{
		double largest = Math.Max(Red, Math.Max(Green, Blue));
		double smallest = Math.Min(Red, Math.Min(Green, Blue));
		double chroma = largest - smallest;

		double hue = chroma <= 0.0 ? HsvColor.NormalizeHue(achromaticHue) : HsvColor.NormalizeHue(60.0 * HueSector(largest, chroma));
		double saturation = largest <= 0.0 ? 0.0 : chroma / largest;

		return new HsvColor(hue, saturation, Value: largest, Alpha);
	}

	/// <summary>Converts the color to hue, saturation and lightness.</summary>
	/// <param name="achromaticHue">
	/// The hue, in degrees, to report when the color is a gray, black or white and has none.
	/// </param>
	/// <returns>The color in HSL; its hue is between <c>0</c>, inclusive, and <c>360</c>, exclusive.</returns>
	public HslColor ToHsl(double achromaticHue = 0.0) => ToHsv(achromaticHue).ToHsl();

	private double HueSector(double largest, double chroma)
	{
		if (largest == Red)
			return (Green - Blue) / chroma;

		return largest == Green ? 2.0 + ((Blue - Red) / chroma) : 4.0 + ((Red - Green) / chroma);
	}

	private static byte ToByte(double channel)
	{
		if (double.IsNaN(channel))
			return 0;

		return (byte)Math.Round(Math.Clamp(channel, 0.0, 1.0) * 255.0, MidpointRounding.AwayFromZero);
	}
}
