namespace Nickelony.Toolkit.Icons;

/// <summary>Converts a <see cref="RasterImage"/> to and from the bytes of a PNG file, in managed code on any platform.</summary>
/// <remarks>
/// <para>
/// The decoder reads every PNG color type and bit depth, the palette, the <c>tRNS</c> transparency and Adam7 interlacing. It verifies the chunk
/// checksums and ignores the chunks that describe color management, so it takes the values as sRGB. An animated PNG decodes as its default image.
/// </para>
/// <para>
/// The encoder writes eight bits per channel: RGB for an image with no transparent pixel, and RGBA otherwise.
/// </para>
/// </remarks>
public static class PngCodec
{
	/// <summary>Reads the pixels of a PNG file.</summary>
	/// <param name="pngBytes">The complete content of the file.</param>
	/// <returns>The image, with 8 bits per channel and straight alpha.</returns>
	/// <exception cref="InvalidDataException">
	/// The bytes are no PNG file, a chunk fails its checksum, the file is truncated, or the image is larger than <see cref="RasterImage.MaxSize"/>.
	/// </exception>
	public static RasterImage Decode(ReadOnlySpan<byte> pngBytes) => PngDecoder.Decode(pngBytes);

	/// <summary>Writes the pixels of an image as a PNG file.</summary>
	/// <param name="image">The image to write.</param>
	/// <returns>The complete content of the file.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	public static byte[] Encode(RasterImage image)
	{
		ArgumentNullException.ThrowIfNull(image);
		return PngWriter.Encode(image);
	}
}
