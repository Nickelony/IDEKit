namespace Nickelony.Toolkit.Imaging.Png.Tests;

/// <summary>
/// Covers the codec against files that encoders other than this package wrote, which the tests keep as small fixtures,
/// and the round trip of those images through this encoder.
/// </summary>
[TestClass]
public sealed class PngOtherEncoderTests
{
	public static IEnumerable<object[]> WicCases => WicPngTestHelpers.Cases();

	public static IEnumerable<object[]> GdiCases => GdiPngTestHelpers.Cases();

	[TestMethod]
	[DynamicData(nameof(GdiCases))]
	public void Decode_AFileGdiPlusWrote_ReturnsTheExpectedPixels(string name, byte[] png, byte[] expected, int width, int height)
	{
		RasterImage image = PngCodec.Decode(png).GetImage();

		Assert.AreEqual(width, image.Width, name);
		Assert.AreEqual(height, image.Height, name);
		Assert.AreSequenceEqual(expected, image.Pixels.ToArray(), name);
	}

	[TestMethod]
	[DynamicData(nameof(GdiCases))]
	public void ReadSize_AFileGdiPlusWrote_ReturnsTheSizeOfTheImage(string name, byte[] png, byte[] expected, int width, int height)
	{
		Assert.AreEqual((width, height), PngCodec.ReadSize(png), name);
		Assert.AreEqual(expected.Length, width * height * 4, name);
	}

	[TestMethod]
	[DynamicData(nameof(WicCases))]
	public void EncodeThenDecode_AnImageTheWindowsImagingComponentWrote_ReturnsTheSamePixels(
		string name,
		byte[] png,
		byte[] expected,
		int width,
		int height
	)
	{
		RasterImage decoded = PngCodec.Decode(png).GetImage();
		RasterImage again = PngCodec.Decode(PngCodec.Encode(decoded)).GetImage();

		Assert.AreEqual(width, again.Width, name);
		Assert.AreEqual(height, again.Height, name);
		Assert.AreSequenceEqual(expected, again.Pixels.ToArray(), name);
	}

	[TestMethod]
	[DynamicData(nameof(GdiCases))]
	public void EncodeThenDecode_AnImageGdiPlusWrote_ReturnsTheSamePixels(string name, byte[] png, byte[] expected, int width, int height)
	{
		RasterImage decoded = PngCodec.Decode(png).GetImage();
		RasterImage again = PngCodec.Decode(PngCodec.Encode(decoded)).GetImage();

		Assert.AreEqual(width, again.Width, name);
		Assert.AreEqual(height, again.Height, name);
		Assert.AreSequenceEqual(expected, again.Pixels.ToArray(), name);
	}

	[TestMethod]
	[DynamicData(nameof(GdiCases))]
	public void Decode_ThroughTheListOfAHost_FindsThePngReader(string name, byte[] png, byte[] expected, int width, int height)
	{
		RasterImage image = ImageDecoderOperations.Decode([PngCodec.Instance], png).GetImage();

		Assert.AreSequenceEqual(expected, image.Pixels.ToArray(), name);
		Assert.AreEqual(width * height * 4, image.Pixels.Length, name);
	}
}
