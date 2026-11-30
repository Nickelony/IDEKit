namespace Nickelony.Toolkit.Imaging;

/// <summary>Reads the image of one file format.</summary>
/// <remarks>
/// <para>
/// A format that holds one image implements <see cref="IImageCodec"/>, which adds the write. A format that holds
/// layers, where the image is only the flattened view of a document, implements this contract alone.
/// </para>
/// <para>
/// A host lists the readers it supports in the order to try them and hands the list to
/// <see cref="ImageReaderOperations"/>. A format with no signature of its own goes last, because its test
/// accepts the data of other formats by chance.
/// </para>
/// </remarks>
public interface IImageReader
{
	/// <summary>The fewest bytes from the start of a file that <see cref="CanRead"/> needs to decide.</summary>
	/// <remarks>
	/// A host that reads only the start of a file to find its format reads at least this many bytes, and
	/// <see cref="ImageReaderOperations.GetMinHeaderLength"/> gives the most that a list of readers needs.
	/// </remarks>
	int MinHeaderLength { get; }

	/// <summary>Tests whether the data holds a file of this format, from its first bytes alone.</summary>
	/// <param name="data">The start of a file or its complete content.</param>
	/// <returns>
	/// <see langword="true"/> when the data looks like this format; <see langword="false"/> when it does not or
	/// holds fewer than <see cref="MinHeaderLength"/> bytes. A <see langword="true"/> promises no successful
	/// <see cref="Decode"/>, because the test reads the header and not the image.
	/// </returns>
	bool CanRead(ReadOnlySpan<byte> data);

	/// <summary>Reads the image of a file of this format.</summary>
	/// <param name="data">The complete content of the file.</param>
	/// <param name="maxPixels">
	/// The most pixels, as width times height, that the image may have. The reader refuses a larger image from its
	/// header, before it allocates any pixel.
	/// </param>
	/// <returns>The image, with 8 bits per channel and straight alpha.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPixels"/> is less than 1.</exception>
	/// <exception cref="InvalidDataException">
	/// The data is no file of this format, it is damaged or truncated, it uses a form that this reader does not
	/// read, or the image has more than <paramref name="maxPixels"/> pixels or a side longer than
	/// <see cref="RasterImage.MaxSize"/>.
	/// </exception>
	RasterImage Decode(ReadOnlySpan<byte> data, int maxPixels);
}
