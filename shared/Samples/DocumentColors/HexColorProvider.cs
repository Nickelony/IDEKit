using System.Globalization;
using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.Samples;

/// <summary>
/// Lists the hexadecimal colors that a quoted string holds, and writes a color back as hexadecimal text
/// or as an <c>rgb</c> call.
/// </summary>
/// <remarks>
/// <para>
/// A color is a string such as <c>"#ff8000"</c>, <c>"#f80"</c> or <c>"#ff8000cc"</c> whose quotes match, and the range
/// covers the digits and the leading <c>#</c> without the quotes. The first presentation keeps the hexadecimal form,
/// with the alpha digits only when the color is not opaque, and the second writes <c>rgb(255, 128, 0)</c>
/// or <c>rgba(255, 128, 0, 0.80)</c>.
/// </para>
/// <para>
/// The language-server provider of the sample answers the same requests from the Lua server,
/// which finds the same strings.
/// </para>
/// </remarks>
internal sealed partial class HexColorProvider : IDocumentColorProvider, IColorPresentationProvider
{
	public Task<IReadOnlyList<DocumentColor>?> GetDocumentColorsAsync(DocumentColorRequest request, CancellationToken cancellationToken = default)
	{
		List<DocumentColor> colors = [];

		foreach (Match match in HexPattern().Matches(request.DocumentText))
		{
			Group digits = match.Groups["hex"];
			colors.Add(new DocumentColor(new TextRange(digits.Index, digits.Length), Parse(digits.Value)));
		}

		return Task.FromResult<IReadOnlyList<DocumentColor>?>(colors);
	}

	public Task<IReadOnlyList<ColorPresentation>> GetColorPresentationsAsync(
		ColorPresentationRequest request,
		CancellationToken cancellationToken = default
	)
	{
		string hex = ToHex(request.Color);
		string call = ToCall(request.Color);

		return Task.FromResult<IReadOnlyList<ColorPresentation>>([
			new ColorPresentation(hex, new TextIncrementalEdit(request.Range, hex)),
			new ColorPresentation(call, new TextIncrementalEdit(request.Range, call)),
		]);
	}

	[GeneratedRegex("""(?<quote>["'])(?<hex>#(?:[0-9A-Fa-f]{8}|[0-9A-Fa-f]{6}|[0-9A-Fa-f]{3}))\k<quote>""", RegexOptions.CultureInvariant)]
	private static partial Regex HexPattern();

	private static RgbColor Parse(string hex)
	{
		string digits = hex[1..];

		if (digits.Length == 3)
			digits = string.Concat(digits.Select(static digit => $"{digit}{digit}"));

		byte red = Channel(digits, 0);
		byte green = Channel(digits, 2);
		byte blue = Channel(digits, 4);
		byte alpha = digits.Length == 8 ? Channel(digits, 6) : byte.MaxValue;

		return RgbColor.FromArgb(new ArgbColor(A: alpha, R: red, G: green, B: blue));
	}

	private static byte Channel(string digits, int index) =>
		byte.Parse(digits.AsSpan(index, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

	private static string ToHex(RgbColor color)
	{
		ArgbColor argb = color.ToArgb();

		string rgb = string.Create(CultureInfo.InvariantCulture, $"#{argb.R:x2}{argb.G:x2}{argb.B:x2}");
		return argb.A == byte.MaxValue ? rgb : string.Create(CultureInfo.InvariantCulture, $"{rgb}{argb.A:x2}");
	}

	private static string ToCall(RgbColor color)
	{
		ArgbColor argb = color.ToArgb();

		return argb.A == byte.MaxValue
			? string.Create(CultureInfo.InvariantCulture, $"rgb({argb.R}, {argb.G}, {argb.B})")
			: string.Create(CultureInfo.InvariantCulture, $"rgba({argb.R}, {argb.G}, {argb.B}, {color.Alpha:0.00})");
	}
}
