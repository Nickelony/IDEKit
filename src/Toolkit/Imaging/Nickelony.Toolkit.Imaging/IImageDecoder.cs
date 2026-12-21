namespace Nickelony.Toolkit.Imaging;

/// <summary>Decodes the image of one file format.</summary>
/// <remarks>
/// <para>
/// A format that holds one image implements <see cref="IImageCodec"/>, which adds the write. A format that holds
/// layers, where the image is only the flattened view of a document, implements this contract alone.
/// </para>
/// <para>
/// A host lists the decoders it supports in the order to try them and hands the list to
/// <see cref="ImageDecoderOperations"/>. A format with no signature of its own goes last, because its test
/// accepts the data of other formats by chance.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a decoder that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IImageDecoder
{
	/// <summary>The fewest bytes from the start of a file that <see cref="CanDecode"/> needs to decide.</summary>
	/// <remarks>
	/// A host that reads only the start of a file to find its format reads at least this many bytes, and
	/// <see cref="ImageDecoderOperations.GetMinHeaderBytes"/> gives the most that a list of decoders needs.
	/// </remarks>
	int MinHeaderBytes { get; }

	/// <summary>Tests whether the data holds a file of this format, from its first bytes alone.</summary>
	/// <param name="data">The start of a file or its complete content.</param>
	/// <returns>
	/// <see langword="true"/> when the data looks like this format; <see langword="false"/> when it does not or
	/// holds fewer than <see cref="MinHeaderBytes"/> bytes. A <see langword="true"/> promises no successful
	/// <see cref="Decode"/>, because the test reads the header and not the image.
	/// </returns>
	bool CanDecode(ReadOnlySpan<byte> data);

	/// <summary>Decodes the image of a file of this format.</summary>
	/// <param name="data">The complete content of the file.</param>
	/// <param name="options">The bounds of the decode; <see cref="ImageDecodeOptions.Default"/> for the usual ones.</param>
	/// <returns>
	/// The image, the pixels of a file that is cut short as <see cref="ImageDecodeOutcome.Incomplete"/>, or the outcome that
	/// says why a legal file gave none: it is of another format, in a form this decoder does not read, larger than the bounds,
	/// or a layered document with no flattened image. The decoder reads the header and returns
	/// <see cref="ImageDecodeOutcome.TooLarge"/> before it allocates any pixel.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">
	/// The file is damaged, or cut short inside its header or the data before its pixels, so no outcome can describe it. A
	/// file cut short later ends as <see cref="ImageDecodeOutcome.Incomplete"/>.
	/// </exception>
	ImageDecodeResult Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options);
}
