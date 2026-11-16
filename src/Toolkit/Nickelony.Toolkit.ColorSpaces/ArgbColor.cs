using System.Globalization;

namespace Nickelony.Toolkit.ColorSpaces;

/// <summary>Describes a color as 8-bit alpha, red, green, and blue channels, independent of any UI toolkit.</summary>
/// <remarks>
/// The alpha channel runs from <c>0</c>, fully transparent, to <c>255</c>, fully opaque. An editor binding converts
/// the value to the toolkit's own color type when it builds a brush or pen, so a shared option or theme never exposes
/// a host color type.
/// </remarks>
public readonly record struct ArgbColor(byte A, byte R, byte G, byte B)
{
	/// <summary>Opaque black, with an alpha of 255.</summary>
	public static ArgbColor Black { get; } = FromRgb(0, 0, 0);

	/// <summary>Opaque white, with an alpha of 255.</summary>
	public static ArgbColor White { get; } = FromRgb(255, 255, 255);

	/// <summary>Creates an opaque color from its red, green, and blue channels.</summary>
	public static ArgbColor FromRgb(byte r, byte g, byte b) => new(A: 255, r, g, b);

	/// <summary>Tries to parse a color written as hexadecimal digits after <c>#</c>.</summary>
	/// <returns>
	/// <see langword="true"/> when the text is a hexadecimal color,
	/// surrounding white space ignored; otherwise, <see langword="false"/> and the color is the default value.
	/// </returns>
	/// <remarks>
	/// The accepted forms are <c>#RGB</c>, <c>#ARGB</c>, <c>#RRGGBB</c>, and <c>#AARRGGBB</c>,
	/// with digits of either case. The alpha channel comes first, as in the WPF and Avalonia notations,
	/// and an omitted alpha is fully opaque; a short form doubles each digit. Color names, <c>rgb(...)</c> functions,
	/// and other toolkit notations are not accepted, so a host that wants one parses it itself.
	/// </remarks>
	public static bool TryParse(string? text, out ArgbColor color) => TryParse(text, out color, out _);

	/// <summary>
	/// Tries to parse a color written as hexadecimal digits after <c>#</c>, and reports whether the text carries
	/// an alpha channel.
	/// </summary>
	/// <param name="text">
	/// The text to parse; see <see cref="TryParse(string?, out ArgbColor)"/> for the accepted forms.
	/// </param>
	/// <param name="color">The parsed color, or the default value when the text is not a hexadecimal color.</param>
	/// <param name="hasAlpha">
	/// <see langword="true"/> for <c>#ARGB</c> and <c>#AARRGGBB</c>,
	/// and <see langword="false"/> for the forms without alpha, whose color is opaque, so an editor that keeps
	/// the alpha of the color it edits can tell a typed alpha from an omitted one.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the text is a hexadecimal color; otherwise, <see langword="false"/>.
	/// </returns>
	public static bool TryParse(string? text, out ArgbColor color, out bool hasAlpha)
	{
		color = default;
		hasAlpha = false;

		if (text is null)
			return false;

		ReadOnlySpan<char> digits = text.AsSpan().Trim();

		if (digits.IsEmpty || digits[0] != '#')
			return false;

		digits = digits[1..];

		bool parsed = digits.Length switch
		{
			3 => TryReadNibbles(digits, hasAlpha: false, shortForm: true, out color),
			4 => TryReadNibbles(digits, hasAlpha: true, shortForm: true, out color),
			6 => TryReadNibbles(digits, hasAlpha: false, shortForm: false, out color),
			8 => TryReadNibbles(digits, hasAlpha: true, shortForm: false, out color),
			_ => false,
		};

		hasAlpha = parsed && digits.Length is 4 or 8;

		return parsed;
	}

	private static bool TryReadNibbles(ReadOnlySpan<char> digits, bool hasAlpha, bool shortForm, out ArgbColor color)
	{
		color = default;

		Span<byte> channels = stackalloc byte[4];

		int channelCount = hasAlpha ? 4 : 3;
		int digitsPerChannel = shortForm ? 1 : 2;

		for (int channel = 0; channel < channelCount; channel++)
		{
			int value = 0;

			for (int digit = 0; digit < digitsPerChannel; digit++)
			{
				int nibble = GetHexValue(digits[(channel * digitsPerChannel) + digit]);

				if (nibble < 0)
					return false;

				value = (value << 4) | nibble;
			}

			channels[channel] = (byte)(shortForm ? (value << 4) | value : value);
		}

		color = hasAlpha
			? new ArgbColor(A: channels[0], R: channels[1], G: channels[2], B: channels[3])
			: FromRgb(channels[0], channels[1], channels[2]);

		return true;
	}

	private static int GetHexValue(char character)
	{
		return character switch
		{
			>= '0' and <= '9' => character - '0',
			>= 'a' and <= 'f' => character - 'a' + 10,
			>= 'A' and <= 'F' => character - 'A' + 10,
			_ => -1,
		};
	}

	/// <summary>
	/// Writes the color as hexadecimal digits after <c>#</c>, in the form
	/// that <see cref="TryParse(string?, out ArgbColor)"/> reads back.
	/// </summary>
	/// <param name="includeAlpha">
	/// <see langword="true"/> for <c>#AARRGGBB</c>, and <see langword="false"/> for <c>#RRGGBB</c>
	/// without the alpha channel.
	/// </param>
	/// <returns>The text, with upper-case digits.</returns>
	public string ToHex(bool includeAlpha = true)
	{
		return includeAlpha
			? string.Create(CultureInfo.InvariantCulture, $"#{A:X2}{R:X2}{G:X2}{B:X2}")
			: string.Create(CultureInfo.InvariantCulture, $"#{R:X2}{G:X2}{B:X2}");
	}

	/// <summary>
	/// Returns the luma of the color as the weighted average of its gamma-compressed channels (Rec. 601).
	/// </summary>
	/// <returns>The luma in the range <c>0</c> to <c>1</c>.</returns>
	/// <remarks>
	/// The exact luminance model does not matter for callers that only decide whether a color is light or dark.
	/// </remarks>
	public double GetLuma() => ((0.299 * R) + (0.587 * G) + (0.114 * B)) / 255.0;

	/// <summary>Blends two colors by the supplied ratio, interpolating every channel.</summary>
	/// <param name="first">The color at a ratio of <c>0</c>.</param>
	/// <param name="second">The color at a ratio of <c>1</c>.</param>
	/// <param name="ratio">
	/// The blend ratio; <c>0</c> returns <paramref name="first"/> and <c>1</c> returns <paramref name="second"/>.
	/// </param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="ratio"/> is outside <c>0</c> to <c>1</c>, or is NaN.
	/// </exception>
	public static ArgbColor Blend(ArgbColor first, ArgbColor second, double ratio)
	{
		// A ratio outside the range extrapolates past the channel bounds, and the byte casts below would wrap such a value silently.
		if (double.IsNaN(ratio) || ratio < 0.0 || ratio > 1.0)
			throw new ArgumentOutOfRangeException(nameof(ratio), ratio, "The blend ratio must be between 0 and 1.");

		double inverseRatio = 1.0 - ratio;

		return new ArgbColor(
			A: (byte)Math.Round((first.A * inverseRatio) + (second.A * ratio)),
			R: (byte)Math.Round((first.R * inverseRatio) + (second.R * ratio)),
			G: (byte)Math.Round((first.G * inverseRatio) + (second.G * ratio)),
			B: (byte)Math.Round((first.B * inverseRatio) + (second.B * ratio))
		);
	}
}
