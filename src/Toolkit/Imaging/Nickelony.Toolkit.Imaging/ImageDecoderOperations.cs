namespace Nickelony.Toolkit.Imaging;

/// <summary>Finds the decoder of a file among the decoders that a host lists, and decodes with it.</summary>
/// <remarks>
/// <para>
/// The decoders are tried in the order given, and the first that recognizes the data decodes it, so a decode that
/// ends in an outcome or throws never falls through to the next decoder. Nothing registers globally: the host names the
/// formats it reads.
/// </para>
/// <para>
/// A decoder with no signature of its own, such as one whose header is a few small numbers, goes last in the list.
/// </para>
/// </remarks>
public static class ImageDecoderOperations
{
	/// <summary>
	/// Gives the number of bytes from the start of a file that is enough for every listed decoder to decide:
	/// the largest <see cref="IImageDecoder.MinHeaderBytes"/> of the list.
	/// </summary>
	/// <param name="decoders">The decoders a host supports.</param>
	/// <returns>The largest <see cref="IImageDecoder.MinHeaderBytes"/> of the list, or 0 for an empty list.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="decoders"/> is <see langword="null"/>.</exception>
	public static int GetMinHeaderBytes(IReadOnlyList<IImageDecoder> decoders)
	{
		ArgumentNullException.ThrowIfNull(decoders);

		int length = 0;

		foreach (IImageDecoder decoder in decoders)
			length = Math.Max(length, decoder.MinHeaderBytes);

		return length;
	}

	/// <summary>Finds the first decoder that recognizes the data.</summary>
	/// <param name="decoders">The decoders a host supports, in the order to try them.</param>
	/// <param name="data">The start of a file or its complete content.</param>
	/// <returns>
	/// The decoder, or <see langword="null"/> when no decoder recognizes the data. A decoder whose
	/// <see cref="IImageDecoder.MinHeaderBytes"/> exceeds the data is skipped.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="decoders"/> is <see langword="null"/>.</exception>
	public static IImageDecoder? Find(IReadOnlyList<IImageDecoder> decoders, ReadOnlySpan<byte> data)
	{
		ArgumentNullException.ThrowIfNull(decoders);

		foreach (IImageDecoder decoder in decoders)
		{
			if (data.Length >= decoder.MinHeaderBytes && decoder.CanDecode(data))
				return decoder;
		}

		return null;
	}

	/// <summary>Decodes a file with the first listed decoder that recognizes it, and refuses a file that is cut short.</summary>
	/// <param name="decoders">The decoders a host supports, in the order to try them.</param>
	/// <param name="data">The complete content of the file.</param>
	/// <param name="options">The bounds of the decode; <see langword="null"/> for <see cref="ImageDecodeOptions.Default"/>.</param>
	/// <returns>
	/// The result of that decoder, or <see cref="ImageDecodeOutcome.Unrecognized"/> when no decoder recognizes the data. It is
	/// never <see cref="ImageDecodeOutcome.Incomplete"/>: a host that shows the part of a cut file calls
	/// <see cref="Find"/> and then <see cref="IImageDecoder.Decode"/>, which returns it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="decoders"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">
	/// The decoder that recognizes the file finds it damaged, or returns <see cref="ImageDecodeOutcome.Incomplete"/>, whose
	/// <see cref="ImageDecodeResult.Message"/> becomes the message of the exception.
	/// </exception>
	public static ImageDecodeResult Decode(IReadOnlyList<IImageDecoder> decoders, ReadOnlySpan<byte> data, ImageDecodeOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(decoders);

		IImageDecoder? decoder = Find(decoders, data);

		if (decoder is null)
			return ImageDecodeResult.Declined(ImageDecodeOutcome.Unrecognized, "No listed decoder recognizes the data as an image file.");

		ImageDecodeResult result = decoder.Decode(data, options ?? ImageDecodeOptions.Default);

		return result.Outcome == ImageDecodeOutcome.Incomplete ? throw new InvalidDataException(result.Message) : result;
	}
}
