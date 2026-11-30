namespace Nickelony.Toolkit.Imaging.Tests;

/// <summary>A <see cref="FakeImageReader"/> that also writes, in the form of the signature byte followed by the pixels.</summary>
internal sealed class FakeImageCodec(byte signature) : IImageCodec
{
	public int MinHeaderLength => 1;

	public bool CanRead(ReadOnlySpan<byte> data) => data.Length >= 1 && data[0] == signature;

	public RasterImage Decode(ReadOnlySpan<byte> data, int maxPixels) => new(1, 1, data[1..5].ToArray());

	public byte[] Encode(RasterImage image) => [signature, .. image.Pixels.Span];
}
