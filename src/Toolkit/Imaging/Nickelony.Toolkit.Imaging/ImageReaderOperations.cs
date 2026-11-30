namespace Nickelony.Toolkit.Imaging;

/// <summary>Finds the reader of a file among the readers that a host lists, and decodes with it.</summary>
/// <remarks>
/// <para>
/// The readers are tried in the order given, and the first that recognizes the data decodes it, so a failed decode
/// never falls through to the next reader. Nothing registers globally: the host names the formats it reads.
/// </para>
/// <para>
/// A reader with no signature of its own, such as one whose header is a few small numbers, goes last in the list.
/// </para>
/// </remarks>
public static class ImageReaderOperations
{
	/// <summary>Gives the fewest bytes from the start of a file that every listed reader needs to decide.</summary>
	/// <param name="readers">The readers a host supports.</param>
	/// <returns>The largest <see cref="IImageReader.MinHeaderLength"/> of the list, or 0 for an empty list.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="readers"/> is <see langword="null"/>.</exception>
	public static int GetMinHeaderLength(IReadOnlyList<IImageReader> readers)
	{
		ArgumentNullException.ThrowIfNull(readers);

		int length = 0;

		foreach (IImageReader reader in readers)
			length = Math.Max(length, reader.MinHeaderLength);

		return length;
	}

	/// <summary>Finds the first reader that recognizes the data.</summary>
	/// <param name="readers">The readers a host supports, in the order to try them.</param>
	/// <param name="data">The start of a file or its complete content.</param>
	/// <returns>
	/// The reader, or <see langword="null"/> when no reader recognizes the data. A reader whose
	/// <see cref="IImageReader.MinHeaderLength"/> exceeds the data is skipped.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="readers"/> is <see langword="null"/>.</exception>
	public static IImageReader? Find(IReadOnlyList<IImageReader> readers, ReadOnlySpan<byte> data)
	{
		ArgumentNullException.ThrowIfNull(readers);

		foreach (IImageReader reader in readers)
		{
			if (data.Length >= reader.MinHeaderLength && reader.CanRead(data))
				return reader;
		}

		return null;
	}

	/// <summary>Reads an image whose format a listed reader recognizes, within the default pixel bound.</summary>
	/// <param name="readers">The readers a host supports, in the order to try them.</param>
	/// <param name="data">The complete content of the file.</param>
	/// <returns>The image, with 8 bits per channel and straight alpha.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="readers"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">
	/// No reader recognizes the data, or the reader that does refuses it as <see cref="IImageReader.Decode"/> says.
	/// </exception>
	public static RasterImage Decode(IReadOnlyList<IImageReader> readers, ReadOnlySpan<byte> data) =>
		Decode(readers, data, RasterImage.DefaultMaxPixels);

	/// <summary>Reads an image whose format a listed reader recognizes.</summary>
	/// <param name="readers">The readers a host supports, in the order to try them.</param>
	/// <param name="data">The complete content of the file.</param>
	/// <param name="maxPixels">The most pixels, as width times height, that the image may have.</param>
	/// <returns>The image, with 8 bits per channel and straight alpha.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="readers"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPixels"/> is less than 1.</exception>
	/// <exception cref="InvalidDataException">
	/// No reader recognizes the data, or the reader that does refuses it as <see cref="IImageReader.Decode"/> says.
	/// </exception>
	public static RasterImage Decode(IReadOnlyList<IImageReader> readers, ReadOnlySpan<byte> data, int maxPixels)
	{
		ArgumentNullException.ThrowIfNull(readers);
		ArgumentOutOfRangeException.ThrowIfLessThan(maxPixels, 1);

		IImageReader reader = Find(readers, data) ?? throw new InvalidDataException("No listed reader recognizes the data as an image file.");

		return reader.Decode(data, maxPixels);
	}
}
