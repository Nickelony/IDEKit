namespace Nickelony.Toolkit.Imaging.Tga;

/// <summary>
/// Converts a <see cref="RasterImage"/> to and from the bytes of a TGA file, in managed code on any platform.
/// </summary>
/// <remarks>
/// <para>
/// A TGA file has no signature at its start, so <see cref="CanDecode"/> accepts a header that makes sense, and it accepts the
/// footer of the second version of the format at the end of the data too. A decoder of this format goes last in the list that
/// <see cref="ImageDecoderOperations"/> tries.
/// </para>
/// <para>
/// The decoder reads the image types 1, 2, 3, 9, 10 and 11 at 8 to 32 bits from every origin. The encoder writes an image at
/// 24 bits, or at 32 bits when a pixel is transparent, with the rows from the top, the footer of the second version, and each
/// row run-length coded when <see cref="TgaEncodeOptions.UseRunLengthCoding"/> says so.
/// </para>
/// <para>
/// The members are static, and <see cref="Instance"/> is the same codec as an <see cref="IImageCodec"/>, for the list that
/// <see cref="ImageDecoderOperations"/> tries.
/// </para>
/// </remarks>
public sealed class TgaCodec : IImageCodec
{
	private TgaCodec() { }

	/// <summary>The codec as an <see cref="IImageCodec"/>, for a host that lists the formats it reads.</summary>
	public static IImageCodec Instance { get; } = new TgaCodec();

	/// <summary>The fewest bytes from the start of a file that <see cref="CanDecode"/> needs: the header.</summary>
	public static int MinHeaderBytes => TgaHeader.Length;

	/// <summary>Tests whether the data ends with the footer of a version 2 file, or starts with a header that makes sense.</summary>
	/// <param name="data">The start of a file or its complete content.</param>
	/// <returns>
	/// <see langword="true"/> when the data ends with the footer signature, which only a whole file shows, or when its first
	/// 18 bytes hold a color map that is none or one, an image type of 1, 2, 3, 9, 10 or 11, a size above zero and a depth of 8,
	/// 15, 16, 24 or 32 bits. The header test is weak, which is why a decoder of this format goes last in a list.
	/// </returns>
	public static bool CanDecode(ReadOnlySpan<byte> data)
	{
		if (data.Length < TgaHeader.Length)
			return false;

		if (data.Length >= TgaHeader.Length + 26 && data[^TgaWriter.FooterSignature.Length..].SequenceEqual(TgaWriter.FooterSignature))
			return true;

		return TgaHeader.Read(data).LooksValid();
	}

	/// <summary>Decodes a TGA file with the default bounds.</summary>
	/// <param name="data">The complete content of the file.</param>
	/// <returns>
	/// The image, with 8 bits per channel and straight alpha, or the outcome that says why none came: the data holds no TGA
	/// header, it is in a form this decoder does not read, or the image is larger than the bounds.
	/// </returns>
	/// <exception cref="InvalidDataException">
	/// The file is damaged, or cut short before its pixels. A file cut short later is <see cref="ImageDecodeOutcome.Incomplete"/>.
	/// </exception>
	public static ImageDecodeResult Decode(ReadOnlySpan<byte> data) => TgaDecoder.Decode(data, ImageDecodeOptions.Default);

	/// <summary>Decodes a TGA file within the given bounds.</summary>
	/// <param name="data">The complete content of the file.</param>
	/// <param name="options">The bounds of the decode.</param>
	/// <returns>
	/// The image, with 8 bits per channel and straight alpha, or the outcome that says why none came; the decoder reads the
	/// header and returns <see cref="ImageDecodeOutcome.TooLarge"/> before it allocates any pixel.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">
	/// The file is damaged, or cut short before its pixels. A file cut short later is <see cref="ImageDecodeOutcome.Incomplete"/>.
	/// </exception>
	public static ImageDecodeResult Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		return TgaDecoder.Decode(data, options);
	}

	/// <summary>Encodes the pixels of an image as a TGA file with the default options.</summary>
	/// <param name="image">The image to encode.</param>
	/// <returns>The complete content of the file.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	public static byte[] Encode(RasterImage image) => Encode(image, TgaEncodeOptions.Default);

	/// <summary>Encodes the pixels of an image as a TGA file.</summary>
	/// <param name="image">The image to encode.</param>
	/// <param name="options">The choices of the encode.</param>
	/// <returns>The complete content of the file.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	public static byte[] Encode(RasterImage image, TgaEncodeOptions options)
	{
		ArgumentNullException.ThrowIfNull(image);
		ArgumentNullException.ThrowIfNull(options);

		return TgaWriter.Encode(image, options);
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
