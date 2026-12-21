namespace Nickelony.Toolkit.Imaging.Tests;

/// <summary>
/// A decoder whose files start with one signature byte, and which records how often the contract was called, so a
/// test sees which decoders the helper asked and in what order. A decoder told that its files are cut short gives an
/// incomplete image.
/// </summary>
internal sealed class FakeImageDecoder(byte signature, int minHeaderBytes = 1, ImageDecodeOutcome? declines = null, bool damaged = false, bool cut = false)
	: IImageDecoder
{
	/// <summary>The number of times <see cref="CanDecode"/> was called.</summary>
	internal int CanDecodeCalls { get; private set; }

	/// <summary>The number of times <see cref="Decode"/> was called.</summary>
	internal int DecodeCalls { get; private set; }

	/// <summary>The options of the last <see cref="Decode"/> call.</summary>
	internal ImageDecodeOptions? LastOptions { get; private set; }

	public int MinHeaderBytes => minHeaderBytes;

	public bool CanDecode(ReadOnlySpan<byte> data)
	{
		CanDecodeCalls++;

		return data.Length >= minHeaderBytes && data[0] == signature;
	}

	public ImageDecodeResult Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options)
	{
		DecodeCalls++;
		LastOptions = options;

		if (damaged)
			throw new InvalidDataException("The fake decoder is told to find the file damaged.");

		if (cut)
			return ImageDecodeResult.FromIncompleteImage(new RasterImage(1, 1, new byte[] { signature, 0, 0, 255 }), "The fake decoder is told that the file is cut short.");

		return declines is { } outcome
			? ImageDecodeResult.Declined(outcome, "The fake decoder is told to decline.", width: 7, height: 9)
			: ImageDecodeResult.FromImage(new RasterImage(1, 1, new byte[] { signature, 0, 0, 255 }));
	}
}
