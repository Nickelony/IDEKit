namespace Nickelony.Toolkit.Imaging.Psd;

/// <summary>
/// Decodes the flattened image of a Photoshop PSD or PSB file, in managed code on any platform.
/// </summary>
/// <remarks>
/// <para>
/// A Photoshop document holds layers, so this decoder reads only the flattened copy that follows them, and never blends the
/// layers itself. It never encodes, because a flat file would be a lossy export that passes for the format.
/// </para>
/// <para>
/// The color modes grayscale and RGB are read at 8, 16 and 32 bits to a channel and CMYK at 8 and 16, raw or packed with
/// PackBits. A 32-bit file stores linear light, which the decoder encodes to sRGB, and CMYK is converted without a color
/// profile.
/// </para>
/// <para>
/// The first channel after the color ones is the alpha of the image only when the file states a negative layer count, which is
/// how Photoshop marks that the channel holds the transparency of the merged image. Otherwise the extra channels are saved
/// selections or spot channels, and the image is opaque. Photoshop mattes the merged colors of a file with transparency
/// against white, and the decoder undoes that, so the colors are straight. No file that Photoshop wrote has checked this
/// reading yet; the tests use files written byte by byte from the specification.
/// </para>
/// <para>
/// Photoshop stores a real flattened copy only while Maximize Compatibility is on. A file whose copy is not real returns
/// <see cref="ImageDecodeOutcome.NoFlattenedImage"/>, and the host tells the user to save the file again with Maximize
/// Compatibility on.
/// </para>
/// <para>
/// The members are static, and <see cref="Instance"/> is the same decoder as an <see cref="IImageDecoder"/>, for the list
/// that <see cref="ImageDecoderOperations"/> tries.
/// </para>
/// </remarks>
public sealed class PsdDecoder : IImageDecoder
{
	private PsdDecoder() { }

	/// <summary>The decoder as an <see cref="IImageDecoder"/>, for a host that lists the formats it reads.</summary>
	public static IImageDecoder Instance { get; } = new PsdDecoder();

	/// <summary>The fewest bytes from the start of a file that <see cref="CanDecode"/> needs: the signature and the version.</summary>
	public static int MinHeaderLength => 6;

	/// <summary>Tests whether the data starts with the signature <c>8BPS</c> and the version 1 of a PSD file or the version 2 of a PSB file.</summary>
	/// <param name="data">The start of a file or its complete content.</param>
	/// <returns><see langword="true"/> when the data starts with the signature and a version.</returns>
	public static bool CanDecode(ReadOnlySpan<byte> data) =>
		data.Length >= MinHeaderLength && data[..4].SequenceEqual("8BPS"u8) && data[4] == 0 && data[5] is 1 or 2;

	/// <summary>Decodes the flattened image of a PSD or PSB file with the default bounds.</summary>
	/// <param name="data">The complete content of the file.</param>
	/// <returns>
	/// The image, with 8 bits per channel and straight alpha, or the outcome that says why none came: the data is no PSD file,
	/// it holds no flattened image, it is in a color mode or a compression this decoder does not read, or the image is larger
	/// than the bounds.
	/// </returns>
	/// <exception cref="InvalidDataException">The file is truncated or damaged.</exception>
	public static ImageDecodeResult Decode(ReadOnlySpan<byte> data) => PsdImageDecoder.Decode(data, ImageDecodeOptions.Default);

	/// <summary>Decodes the flattened image of a PSD or PSB file within the given bounds.</summary>
	/// <param name="data">The complete content of the file.</param>
	/// <param name="options">The bounds of the decode.</param>
	/// <returns>
	/// The image, with 8 bits per channel and straight alpha, or the outcome that says why none came; the decoder reads the
	/// header and returns <see cref="ImageDecodeOutcome.TooLarge"/> before it allocates any pixel.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">The file is truncated or damaged.</exception>
	public static ImageDecodeResult Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		return PsdImageDecoder.Decode(data, options);
	}

	/// <inheritdoc/>
	int IImageDecoder.MinHeaderLength => MinHeaderLength;

	/// <inheritdoc/>
	bool IImageDecoder.CanDecode(ReadOnlySpan<byte> data) => CanDecode(data);

	/// <inheritdoc/>
	ImageDecodeResult IImageDecoder.Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options) => Decode(data, options);
}
