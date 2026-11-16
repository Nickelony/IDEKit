namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// The fields of the IHDR chunk of a PNG file: the size, the sample depth, the color type and the interlace method.
/// </summary>
internal sealed record PngLayout(int Width, int Height, int Depth, int ColorType, bool Interlaced)
{
	/// <summary>The number of samples in one pixel.</summary>
	internal int Channels =>
		ColorType switch
		{
			0 or 3 => 1,
			4 => 2,
			2 => 3,
			_ => 4,
		};

	internal int BitsPerPixel => Channels * Depth;
}
