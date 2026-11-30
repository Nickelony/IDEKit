namespace Nickelony.Toolkit.Imaging.Png;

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
/// <para>
/// The members are static, and <see cref="Instance"/> is the same codec as an <see cref="IImageCodec"/>, for the
/// list that <see cref="ImageReaderOperations"/> tries.
/// </para>
/// </remarks>
public sealed class PngCodec : IImageCodec
{
	private PngCodec() { }

	/// <summary>The codec as an <see cref="IImageCodec"/>, for a host that lists the formats it reads.</summary>
	public static IImageCodec Instance { get; } = new PngCodec();

	/// <summary>The fewest bytes from the start of a file that <see cref="CanRead"/> needs: the signature.</summary>
	public static int MinHeaderLength => PngChunkOperations.SignatureLength;

	/// <summary>Tests whether the data starts with the signature of a PNG file.</summary>
	/// <param name="data">The start of a file or its complete content.</param>
	/// <returns><see langword="true"/> when the data starts with the PNG signature.</returns>
	public static bool CanRead(ReadOnlySpan<byte> data) => data.StartsWith(PngChunkOperations.Signature);

	/// <summary>Reads the width and height of a PNG file from its header chunk, without reading the image data.</summary>
	/// <param name="pngBytes">The start of the file, which needs the first 33 bytes, or its complete content.</param>
	/// <returns>The width and the height in pixels.</returns>
	/// <exception cref="InvalidDataException">
	/// The bytes are no PNG file, the header chunk is truncated or fails its checksum, or the header states a size or a
	/// layout that this decoder does not read.
	/// </exception>
	public static (int Width, int Height) ReadSize(ReadOnlySpan<byte> pngBytes) => PngDecoder.ReadSize(pngBytes);

	/// <summary>Reads the pixels of a PNG file whose image has at most <see cref="RasterImage.DefaultMaxPixels"/> pixels.</summary>
	/// <param name="pngBytes">The complete content of the file.</param>
	/// <returns>The image, with 8 bits per channel and straight alpha.</returns>
	/// <exception cref="InvalidDataException">
	/// The bytes are no PNG file, a chunk fails its checksum, the file is truncated, or the image is larger
	/// than <see cref="RasterImage.MaxSize"/> or has more than <see cref="RasterImage.DefaultMaxPixels"/> pixels.
	/// </exception>
	public static RasterImage Decode(ReadOnlySpan<byte> pngBytes) => PngDecoder.Decode(pngBytes, RasterImage.DefaultMaxPixels);

	/// <summary>Reads the pixels of a PNG file whose image has at most the given number of pixels.</summary>
	/// <param name="pngBytes">The complete content of the file.</param>
	/// <param name="maxPixels">
	/// The most pixels, as width times height, that the image may have. The decoder reads the header and refuses
	/// a larger image before it allocates any pixel, so a few kilobytes of data cannot allocate hundreds of megabytes.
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

	/// <inheritdoc/>
	int IImageReader.MinHeaderLength => MinHeaderLength;

	/// <inheritdoc/>
	bool IImageReader.CanRead(ReadOnlySpan<byte> data) => CanRead(data);

	/// <inheritdoc/>
	RasterImage IImageReader.Decode(ReadOnlySpan<byte> data, int maxPixels) => Decode(data, maxPixels);

	/// <inheritdoc/>
	byte[] IImageCodec.Encode(RasterImage image) => Encode(image);
}
