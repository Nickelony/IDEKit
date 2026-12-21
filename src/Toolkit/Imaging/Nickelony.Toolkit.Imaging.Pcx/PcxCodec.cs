namespace Nickelony.Toolkit.Imaging.Pcx;

/// <summary>
/// Converts a <see cref="RasterImage"/> to and from the bytes of a PCX file, in managed code on any platform.
/// </summary>
/// <remarks>
/// <para>
/// The decoder reads the 8-bit form with the palette of 256 colors at the end of the file and the 24-bit form in three planes,
/// both run-length coded. The encoder writes the 8-bit form for an image of at most 256 colors and the 24-bit form for any other,
/// and drops the alpha, because the format has none.
/// </para>
/// <para>
/// The members are static, and <see cref="Instance"/> is the same codec as an <see cref="IImageCodec"/>, for the list that
/// <see cref="ImageDecoderOperations"/> tries.
/// </para>
/// </remarks>
public sealed class PcxCodec : IImageCodec
{
	private PcxCodec() { }

	/// <summary>The codec as an <see cref="IImageCodec"/>, for a host that lists the formats it reads.</summary>
	public static IImageCodec Instance { get; } = new PcxCodec();

	/// <summary>The fewest bytes from the start of a file that <see cref="CanDecode"/> needs: the manufacturer, version, encoding and bit depth.</summary>
	public static int MinHeaderBytes => 4;

	/// <summary>Tests whether the data starts with the manufacturer byte, a version, the run-length encoding byte and a bit depth of a PCX file.</summary>
	/// <param name="data">The start of a file or its complete content.</param>
	/// <returns><see langword="true"/> when the first four bytes look like a PCX header.</returns>
	public static bool CanDecode(ReadOnlySpan<byte> data) =>
		data.Length >= MinHeaderBytes && data[0] == 0x0A && data[1] is 0 or 2 or 3 or 4 or 5 && data[2] == 1 && data[3] is 1 or 2 or 4 or 8;

	/// <summary>Decodes a PCX file with the default bounds.</summary>
	/// <param name="data">The complete content of the file.</param>
	/// <returns>
	/// The image, with 8 bits per channel and an opaque alpha, or the outcome that says why none came: the data is no PCX file,
	/// it is in a form this decoder does not read, or the image is larger than the bounds.
	/// </returns>
	/// <exception cref="InvalidDataException">
	/// The file is damaged, cut short before its pixels, or cut short anywhere in the 8-bit form, whose palette ends the file.
	/// A 24-bit file cut short later is <see cref="ImageDecodeOutcome.Incomplete"/>.
	/// </exception>
	public static ImageDecodeResult Decode(ReadOnlySpan<byte> data) => PcxDecoder.Decode(data, ImageDecodeOptions.Default);

	/// <summary>Decodes a PCX file within the given bounds.</summary>
	/// <param name="data">The complete content of the file.</param>
	/// <param name="options">The bounds of the decode.</param>
	/// <returns>
	/// The image, with 8 bits per channel and an opaque alpha, or the outcome that says why none came; the decoder reads the
	/// header and returns <see cref="ImageDecodeOutcome.TooLarge"/> before it allocates any pixel.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">
	/// The file is damaged, cut short before its pixels, or cut short anywhere in the 8-bit form, whose palette ends the file.
	/// A 24-bit file cut short later is <see cref="ImageDecodeOutcome.Incomplete"/>.
	/// </exception>
	public static ImageDecodeResult Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		return PcxDecoder.Decode(data, options);
	}

	/// <summary>Encodes the pixels of an image as a PCX file.</summary>
	/// <param name="image">The image to encode.</param>
	/// <returns>The complete content of the file; the alpha of the pixels is not stored.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	public static byte[] Encode(RasterImage image)
	{
		ArgumentNullException.ThrowIfNull(image);
		return PcxWriter.Encode(image);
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
