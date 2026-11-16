namespace Nickelony.Toolkit.ColorSpaces;

/// <summary>Describes a color by its hue, saturation, lightness and alpha, independent of any UI toolkit.</summary>
/// <remarks>
/// The hue is an angle in degrees that the conversions read modulo <c>360</c>, and the saturation,
/// the lightness and the alpha channel are between <c>0</c> and <c>1</c>. White and black have no saturation and a gray
/// has no hue, yet this value keeps them, and the conversion to <see cref="HsvColor"/> copies the hue as it is.
/// </remarks>
public readonly record struct HslColor(double Hue, double Saturation, double Lightness, double Alpha = 1.0)
{
	/// <summary>Converts the color to hue, saturation and value, keeping the hue as it is.</summary>
	/// <returns>The color in HSV.</returns>
	public HsvColor ToHsv()
	{
		double value = Lightness + (Saturation * Math.Min(Lightness, 1.0 - Lightness));
		return new HsvColor(Hue, Saturation: value <= 0.0 ? 0.0 : 2.0 * (1.0 - (Lightness / value)), value, Alpha);
	}

	/// <summary>Converts the color to red, green and blue.</summary>
	/// <returns>The color in RGB, with the alpha channel unchanged.</returns>
	public RgbColor ToRgb() => ToHsv().ToRgb();
}
