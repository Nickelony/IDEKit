namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Converts a <see cref="RasterImage"/> to and from the bytes of a PNG file, in managed code on any platform.
/// </summary>
/// <remarks>
/// <para>
/// The decoder reads every PNG color type and bit depth, the palette, the <c>tRNS</c> transparency
/// and Adam7 interlacing. It verifies the chunk checksums and ignores the chunks that describe color management,
/// so it takes the values as sRGB. An animated PNG decodes as its default image. It inflates and unfilters one scanline
/// at a time, so the memory it holds besides the compressed bytes is the pixels of the result.
/// </para>
/// <para>
/// The encoder writes eight bits per channel: RGB for an image with no transparent pixel, and RGBA otherwise.
/// </para>
/// </remarks>
public static class PngCodec
{
	/// <summary>
	/// The most pixels that <see cref="Decode(ReadOnlySpan{byte})"/> reads from one image, which is a square
	/// of 4096 pixels.
	/// </summary>
	public static int DefaultMaxPixels => 4096 * 4096;

	/// <summary>Reads the pixels of a PNG file whose image has at most <see cref="DefaultMaxPixels"/> pixels.</summary>
	/// <param name="pngBytes">The complete content of the file.</param>
	/// <returns>The image, with 8 bits per channel and straight alpha.</returns>
	/// <exception cref="InvalidDataException">
	/// The bytes are no PNG file, a chunk fails its checksum, the file is truncated, or the image is larger
	/// than <see cref="RasterImage.MaxSize"/> or has more than <see cref="DefaultMaxPixels"/> pixels.
	/// </exception>
	public static RasterImage Decode(ReadOnlySpan<byte> pngBytes) => PngDecoder.Decode(pngBytes, DefaultMaxPixels);

	/// <summary>Reads the pixels of a PNG file whose image has at most the given number of pixels.</summary>
	/// <param name="pngBytes">The complete content of the file.</param>
	/// <param name="maxPixels">
	/// The most pixels, as width times height, that the image may have. The decoder reads the size from the header
	/// and refuses a larger image before it allocates any pixel, so a few kilobytes of compressed data cannot make
	/// it allocate hundreds of megabytes.
	/// </param>
	/// <returns>The image, with 8 bits per channel and straight alpha.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPixels"/> is less than 1.</exception>
	/// <exception cref="InvalidDataException">
	/// The bytes are no PNG file, a chunk fails its checksum, the file is truncated, or the image is larger
	/// than <see cref="RasterImage.MaxSize"/> or has more than <paramref name="maxPixels"/> pixels.
	/// </exception>
	public static RasterImage Decode(ReadOnlySpan<byte> pngBytes, int maxPixels)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(maxPixels, 1);
		return PngDecoder.Decode(pngBytes, maxPixels);
	}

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
