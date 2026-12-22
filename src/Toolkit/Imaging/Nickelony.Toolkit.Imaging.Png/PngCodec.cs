namespace Nickelony.Toolkit.Imaging.Png;

/// <summary>
/// Converts a <see cref="RasterImage"/> to and from the bytes of a PNG file, in managed code on any platform.
/// </summary>
/// <remarks>
/// <para>
/// The decoder reads every PNG color type and bit depth, the palette, the <c>tRNS</c> transparency
/// and Adam7 interlacing. It verifies the chunk checksums and ignores the chunks that describe color management,
/// so it takes the values as sRGB. An animated PNG decodes as its default image. It inflates and unfilters one scanline
/// at a time, so the memory it holds besides the compressed bytes is the pixels of the result. A file with a critical
/// chunk that this decoder does not know ends as <see cref="ImageDecodeOutcome.Unsupported"/>.
/// </para>
/// <para>
/// The encoder writes eight bits per channel: RGB for an image with no transparent pixel, and RGBA otherwise.
/// </para>
/// <para>
/// The members are static, and <see cref="Instance"/> is the same codec as an <see cref="IImageCodec"/>, for the
/// list that <see cref="ImageDecoderOperations"/> tries.
/// </para>
/// </remarks>
public sealed class PngCodec : IImageCodec
{
	private PngCodec() { }

	/// <summary>The codec as an <see cref="IImageCodec"/>, for a host that lists the formats it reads.</summary>
	public static IImageCodec Instance { get; } = new PngCodec();

	/// <summary>The fewest bytes from the start of a file that <see cref="CanDecode"/> needs: the signature.</summary>
	public static int MinHeaderBytes => PngChunkOperations.SignatureLength;

	/// <summary>Tests whether the data starts with the signature of a PNG file.</summary>
	/// <param name="data">The start of a file or its complete content.</param>
	/// <returns><see langword="true"/> when the data starts with the PNG signature.</returns>
	public static bool CanDecode(ReadOnlySpan<byte> data) => data.StartsWith(PngChunkOperations.Signature);

	/// <summary>Reads the width and height of a PNG file from its header chunk, without reading the image data.</summary>
	/// <param name="data">The start of the file, which needs the first 33 bytes, or its complete content.</param>
	/// <returns>
	/// The width and the height in pixels, which may be larger than <see cref="RasterImage.MaxSize"/>: the size of a legal file that
	/// a decode would refuse is what a host wants to show.
	/// </returns>
	/// <exception cref="InvalidDataException">
	/// The bytes are no PNG file, the header chunk is truncated or fails its checksum, or the header states a layout that
	/// this decoder does not read.
	/// </exception>
	public static (int Width, int Height) ReadSize(ReadOnlySpan<byte> data) => PngDecoder.ReadSize(data);

	/// <summary>Decodes a PNG file with the default bounds.</summary>
	/// <param name="data">The complete content of the file.</param>
	/// <returns>
	/// The image, with 8 bits per channel and straight alpha, or the outcome that says why none came: the data is no PNG
	/// file, it holds a critical chunk this decoder lacks, or the image is larger than the bounds.
	/// </returns>
	/// <exception cref="InvalidDataException">
	/// A whole chunk fails its checksum, or the file is damaged or cut short before its image data. A file cut short later is
	/// <see cref="ImageDecodeOutcome.Incomplete"/>.
	/// </exception>
	public static ImageDecodeResult Decode(ReadOnlySpan<byte> data) => PngDecoder.Decode(data, ImageDecodeOptions.Default);

	/// <summary>Decodes a PNG file within the given bounds.</summary>
	/// <param name="data">The complete content of the file.</param>
	/// <param name="options">The bounds of the decode.</param>
	/// <returns>
	/// The image, with 8 bits per channel and straight alpha, or the outcome that says why none came; the decoder reads the
	/// header and returns <see cref="ImageDecodeOutcome.TooLarge"/> before it allocates any pixel.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">
	/// A whole chunk fails its checksum, or the file is damaged or cut short before its image data. A file cut short later is
	/// <see cref="ImageDecodeOutcome.Incomplete"/>.
	/// </exception>
	public static ImageDecodeResult Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		return PngDecoder.Decode(data, options);
	}

	/// <summary>Encodes the pixels of an image as a PNG file, with the options of <see cref="PngEncodeOptions.Default"/>.</summary>
	/// <param name="image">The image to encode.</param>
	/// <returns>The complete content of the file.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	public static byte[] Encode(RasterImage image) => Encode(image, PngEncodeOptions.Default);

	/// <summary>Encodes the pixels of an image as a PNG file.</summary>
	/// <param name="image">The image to encode.</param>
	/// <param name="options">The trade between the size of the file and the time it takes.</param>
	/// <returns>The complete content of the file.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	public static byte[] Encode(RasterImage image, PngEncodeOptions options)
	{
		ArgumentNullException.ThrowIfNull(image);
		ArgumentNullException.ThrowIfNull(options);

		return PngWriter.Encode(image.Pixels.Span, image.Width, image.Height, bgra: false, options);
	}

	/// <summary>
	/// Encodes pixels in the order blue, green, red, alpha as a PNG file, with the options of
	/// <see cref="PngEncodeOptions.Default"/>.
	/// </summary>
	/// <param name="pixels">The pixels, four bytes each, row by row from the top, with straight alpha.</param>
	/// <param name="width">The width in pixels, from 1 to <see cref="RasterImage.MaxSize"/>.</param>
	/// <param name="height">The height in pixels, from 1 to <see cref="RasterImage.MaxSize"/>.</param>
	/// <returns>The complete content of the file.</returns>
	/// <exception cref="ArgumentOutOfRangeException">A size is outside its range.</exception>
	/// <exception cref="ArgumentException"><paramref name="pixels"/> does not hold exactly four bytes for each pixel.</exception>
	public static byte[] EncodeBgra(ReadOnlySpan<byte> pixels, int width, int height) => EncodeBgra(pixels, width, height, PngEncodeOptions.Default);

	/// <summary>
	/// Encodes pixels in the order blue, green, red, alpha as a PNG file, which spares a host that holds BGRA pixels the
	/// copy that wraps them in an image after a swap of two channels.
	/// </summary>
	/// <param name="pixels">The pixels, four bytes each, row by row from the top, with straight alpha.</param>
	/// <param name="width">The width in pixels, from 1 to <see cref="RasterImage.MaxSize"/>.</param>
	/// <param name="height">The height in pixels, from 1 to <see cref="RasterImage.MaxSize"/>.</param>
	/// <param name="options">The trade between the size of the file and the time it takes.</param>
	/// <returns>The complete content of the file.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">A size is outside its range.</exception>
	/// <exception cref="ArgumentException"><paramref name="pixels"/> does not hold exactly four bytes for each pixel.</exception>
	public static byte[] EncodeBgra(ReadOnlySpan<byte> pixels, int width, int height, PngEncodeOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(width, RasterImage.MaxSize);
		ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(height, RasterImage.MaxSize);

		if (pixels.Length != (long)width * height * 4)
			throw new ArgumentException($"A {width} by {height} image holds {(long)width * height * 4} bytes of pixels, not {pixels.Length}.", nameof(pixels));

		return PngWriter.Encode(pixels, width, height, bgra: true, options);
	}

	/// <inheritdoc/>
	int IImageDecoder.MinHeaderBytes => MinHeaderBytes;

	/// <inheritdoc/>
	bool IImageDecoder.CanDecode(ReadOnlySpan<byte> data) => CanDecode(data);

	/// <inheritdoc/>
	ImageDecodeResult IImageDecoder.Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options) => Decode(data, options);

	/// <inheritdoc/>
	byte[] IImageCodec.Encode(RasterImage image) => Encode(image);
}
