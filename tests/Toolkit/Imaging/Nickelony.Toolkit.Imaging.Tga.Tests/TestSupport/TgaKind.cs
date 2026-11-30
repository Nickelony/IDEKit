namespace Nickelony.Toolkit.Imaging.Tga.Tests;

/// <summary>One layout of the pixels of a TGA file: color-mapped, true-color or grayscale, at a depth, with alpha bits and a color map.</summary>
/// <param name="Name">What the layout is called in a test report.</param>
/// <param name="Depth">The bits of one pixel.</param>
/// <param name="ColorMapped">Whether the pixels are indexes into the color map.</param>
/// <param name="Gray">Whether the pixels are gray values.</param>
/// <param name="AlphaBits">The alpha bits that the descriptor states.</param>
/// <param name="MapBits">The bits of one color map entry, or 0 for no map.</param>
/// <param name="MapPresent">Whether a true-color or grayscale file carries a color map that nothing reads.</param>
public sealed record TgaKind(string Name, int Depth, bool ColorMapped = false, bool Gray = false, int AlphaBits = 0, int MapBits = 0, bool MapPresent = false)
{
	/// <summary>Every layout that the corpus covers.</summary>
	internal static readonly TgaKind[] All =
	[
		new("indexed with a 24-bit map", 8, ColorMapped: true, MapBits: 24),
		new("indexed with a 32-bit map and alpha", 8, ColorMapped: true, MapBits: 32, AlphaBits: 8),
		new("indexed with a 16-bit map", 8, ColorMapped: true, MapBits: 16),
		new("true color at 15 bits", 15),
		new("true color at 16 bits", 16),
		new("true color at 16 bits with an alpha bit", 16, AlphaBits: 1),
		new("true color at 24 bits", 24),
		new("true color at 24 bits beside a map", 24, MapBits: 24, MapPresent: true),
		new("true color at 32 bits without alpha bits", 32),
		new("true color at 32 bits with alpha", 32, AlphaBits: 8),
		new("gray at 8 bits", 8, Gray: true),
		new("gray at 16 bits with alpha", 16, Gray: true, AlphaBits: 8),
		new("gray at 16 bits without alpha bits", 16, Gray: true),
		new("indexed with a 15-bit map", 8, ColorMapped: true, MapBits: 15),
		new("indexed with a 32-bit map and no alpha bits", 8, ColorMapped: true, MapBits: 32),
	];

	public override string ToString() => Name;
}
