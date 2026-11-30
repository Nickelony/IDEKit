namespace Nickelony.Toolkit.Imaging.Tests;

/// <summary>A <see cref="FakeImageDecoder"/> that also encodes, in the form of the signature byte followed by the pixels.</summary>
internal sealed class FakeImageCodec(byte signature) : IImageCodec
{
	public int MinHeaderLength => 1;

	public bool CanDecode(ReadOnlySpan<byte> data) => data.Length >= 1 && data[0] == signature;

	public ImageDecodeResult Decode(ReadOnlySpan<byte> data, ImageDecodeOptions options) =>
		ImageDecodeResult.FromImage(new RasterImage(1, 1, data[1..5].ToArray()));

	public byte[] Encode(RasterImage image) => [signature, .. image.Pixels.Span];
}
