namespace Nickelony.Toolkit.Imaging.Tests;

/// <summary>
/// A reader whose files start with one signature byte, and which records how often the contract was called, so a
/// test sees which readers the helper asked and in what order.
/// </summary>
internal sealed class FakeImageReader(byte signature, int minHeaderLength = 1, bool failsToDecode = false) : IImageReader
{
	/// <summary>The number of times <see cref="CanRead"/> was called.</summary>
	internal int CanReadCalls { get; private set; }

	/// <summary>The number of times <see cref="Decode"/> was called.</summary>
	internal int DecodeCalls { get; private set; }

	/// <summary>The pixel bound of the last <see cref="Decode"/> call.</summary>
	internal int LastMaxPixels { get; private set; }

	public int MinHeaderLength => minHeaderLength;

	public bool CanRead(ReadOnlySpan<byte> data)
	{
		CanReadCalls++;

		return data.Length >= minHeaderLength && data[0] == signature;
	}

	public RasterImage Decode(ReadOnlySpan<byte> data, int maxPixels)
	{
		DecodeCalls++;
		LastMaxPixels = maxPixels;

		return failsToDecode ? throw new InvalidDataException("The fake reader is told to fail.") : new RasterImage(1, 1, new byte[] { signature, 0, 0, 255 });
	}
}
