namespace Nickelony.CodeKit.LanguageFeatures.DocumentColors;

/// <summary>
/// Represents a color by its red, green, blue and alpha channels, each between 0 and 1, as the language server protocol
/// writes it.
/// </summary>
/// <remarks>
/// The default value is transparent black. A host converts to the byte channels of its engine
/// with <see cref="RedByte"/> and its siblings, which round to the nearest byte.
/// </remarks>
public readonly record struct RgbaColor
{
	/// <param name="red">The red channel, between 0 and 1.</param>
	/// <param name="green">The green channel, between 0 and 1.</param>
	/// <param name="blue">The blue channel, between 0 and 1.</param>
	/// <param name="alpha">The alpha channel, between 0 for transparent and 1 for opaque.</param>
	/// <exception cref="ArgumentOutOfRangeException">A channel is not a number between 0 and 1.</exception>
	public RgbaColor(double red, double green, double blue, double alpha = 1.0)
	{
		Red = Validate(red, nameof(red));
		Green = Validate(green, nameof(green));
		Blue = Validate(blue, nameof(blue));
		Alpha = Validate(alpha, nameof(alpha));
	}

	/// <summary>The red channel, between 0 and 1.</summary>
	public double Red { get; }

	/// <summary>The green channel, between 0 and 1.</summary>
	public double Green { get; }

	/// <summary>The blue channel, between 0 and 1.</summary>
	public double Blue { get; }

	/// <summary>The alpha channel, between 0 for transparent and 1 for opaque.</summary>
	public double Alpha { get; }

	/// <summary>The red channel as a byte.</summary>
	public byte RedByte => ToByte(Red);

	/// <summary>The green channel as a byte.</summary>
	public byte GreenByte => ToByte(Green);

	/// <summary>The blue channel as a byte.</summary>
	public byte BlueByte => ToByte(Blue);

	/// <summary>The alpha channel as a byte.</summary>
	public byte AlphaByte => ToByte(Alpha);

	/// <summary>Creates a color from byte channels.</summary>
	/// <param name="red">The red channel.</param>
	/// <param name="green">The green channel.</param>
	/// <param name="blue">The blue channel.</param>
	/// <param name="alpha">The alpha channel, where 255 is opaque.</param>
	/// <returns>The color whose channels are the bytes divided by 255.</returns>
	public static RgbaColor FromBytes(byte red, byte green, byte blue, byte alpha = byte.MaxValue) =>
		new(red: red / 255.0, green: green / 255.0, blue: blue / 255.0, alpha: alpha / 255.0);

	private static byte ToByte(double channel) => (byte)Math.Round(channel * 255.0, MidpointRounding.AwayFromZero);

	private static double Validate(double channel, string parameterName)
	{
		if (double.IsNaN(channel) || channel < 0.0 || channel > 1.0)
			throw new ArgumentOutOfRangeException(parameterName, channel, "A color channel is a number between 0 and 1.");

		return channel;
	}
}
