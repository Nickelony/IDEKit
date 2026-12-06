namespace Nickelony.Toolkit.ColorSpaces;

/// <summary>Describes a color by its hue, saturation, value and alpha, independent of any UI toolkit.</summary>
/// <remarks>
/// <para>
/// The hue is an angle in degrees, and the conversions read it modulo <c>360</c>,
/// so <c>360</c> is red again. The saturation, the value and the alpha channel are between <c>0</c> and <c>1</c>.
/// </para>
/// <para>
/// A gray has no hue and black has no saturation, yet this value keeps both: an editor that changes the saturation
/// or the value finds the hue where the user left it, and the conversion to <see cref="HslColor"/> copies it.
/// </para>
/// </remarks>
public readonly record struct HsvColor(double Hue, double Saturation, double Value, double Alpha = 1.0)
{
	/// <summary>Reduces a hue to the range <c>0</c>, inclusive, to <c>360</c>, exclusive.</summary>
	/// <param name="hue">
	/// The hue in degrees; a negative hue wraps, and a value that is not a finite number becomes <c>0</c>.
	/// </param>
	/// <returns>The equivalent hue in the range.</returns>
	public static double NormalizeHue(double hue)
	{
		if (!double.IsFinite(hue))
			return 0.0;

		double reduced = hue % 360.0;
		double wrapped = reduced < 0.0 ? reduced + 360.0 : reduced;

		// A tiny negative hue rounds up to 360 when 360 is added, and the range excludes 360.
		return wrapped >= 360.0 ? 0.0 : wrapped;
	}

	/// <summary>Converts the color to red, green and blue.</summary>
	/// <returns>The color in RGB, with the alpha channel unchanged.</returns>
	public RgbColor ToRgb()
	{
		double chroma = Value * Saturation;
		double sector = NormalizeHue(Hue) / 60.0;
		double second = chroma * (1.0 - Math.Abs((sector % 2.0) - 1.0));
		double offset = Value - chroma;

		(double red, double green, double blue) = (int)sector switch
		{
			0 => (chroma, second, 0.0),
			1 => (second, chroma, 0.0),
			2 => (0.0, chroma, second),
			3 => (0.0, second, chroma),
			4 => (second, 0.0, chroma),
			_ => (chroma, 0.0, second),
		};

		return new RgbColor(Red: red + offset, Green: green + offset, Blue: blue + offset, Alpha);
	}

	/// <summary>Converts the color to hue, saturation and lightness, keeping the hue as it is.</summary>
	/// <returns>The color in HSL.</returns>
	public HslColor ToHsl()
	{
		double lightness = Value * (1.0 - (Saturation / 2.0));
		double room = Math.Min(lightness, 1.0 - lightness);

		return new HslColor(Hue, Saturation: room <= 0.0 ? 0.0 : (Value - lightness) / room, lightness, Alpha);
	}

	/// <summary>Reads one channel as a position between <c>0</c> and <c>1</c>.</summary>
	/// <param name="channel">The channel to read.</param>
	/// <returns>
	/// The hue divided by <c>360</c> for <see cref="ColorChannel.Hue"/>, where a hue of exactly <c>360</c> reads
	/// as <c>1</c> so a slider keeps its thumb at the end of the range, and the channel itself for any other.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="channel"/> is not a member of <see cref="ColorChannel"/>.
	/// </exception>
	public double GetChannel(ColorChannel channel)
	{
		return channel switch
		{
			ColorChannel.Hue => Hue == 360.0 ? 1.0 : NormalizeHue(Hue) / 360.0,
			ColorChannel.Saturation => Saturation,
			ColorChannel.Value => Value,
			ColorChannel.Alpha => Alpha,
			ColorChannel.Red => ToRgb().Red,
			ColorChannel.Green => ToRgb().Green,
			ColorChannel.Blue => ToRgb().Blue,
			_ => throw new ArgumentOutOfRangeException(nameof(channel), channel, "The channel is not a member of ColorChannel."),
		};
	}

	/// <summary>Replaces one channel with a position between <c>0</c> and <c>1</c>.</summary>
	/// <param name="channel">The channel to replace.</param>
	/// <param name="position">
	/// The new position of the channel, clamped to <c>0</c> to <c>1</c>; a hue position of <c>1</c>
	/// is <c>360</c> degrees.
	/// </param>
	/// <returns>
	/// The changed color. A red, green or blue channel changes through RGB, and the hue stays when the result has none.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="channel"/> is not a member of <see cref="ColorChannel"/>.
	/// </exception>
	public HsvColor WithChannel(ColorChannel channel, double position)
	{
		double clamped = double.IsNaN(position) ? 0.0 : Math.Clamp(position, 0.0, 1.0);

		return channel switch
		{
			ColorChannel.Hue => this with { Hue = clamped * 360.0 },
			ColorChannel.Saturation => this with { Saturation = clamped },
			ColorChannel.Value => this with { Value = clamped },
			ColorChannel.Alpha => this with { Alpha = clamped },
			ColorChannel.Red => (ToRgb() with { Red = clamped }).ToHsv(Hue),
			ColorChannel.Green => (ToRgb() with { Green = clamped }).ToHsv(Hue),
			ColorChannel.Blue => (ToRgb() with { Blue = clamped }).ToHsv(Hue),
			_ => throw new ArgumentOutOfRangeException(nameof(channel), channel, "The channel is not a member of ColorChannel."),
		};
	}
}
