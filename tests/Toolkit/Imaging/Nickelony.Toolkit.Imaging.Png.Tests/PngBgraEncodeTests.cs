namespace Nickelony.Toolkit.Imaging.Png.Tests;

/// <summary>Covers the entry that encodes pixels in the order blue, green, red, alpha.</summary>
[TestClass]
public sealed class PngBgraEncodeTests
{
	public static IEnumerable<object[]> Cases()
	{
		foreach (int width in new[] { 1, 2, 3, 4, 5, 8, 13, 16, 31, 64 })
		{
			foreach (bool transparent in new[] { false, true })
			{
				foreach (PngEncodeMode mode in Enum.GetValues<PngEncodeMode>())
					yield return new object[] { width, 5, transparent, mode };
			}
		}
	}

	private static byte[] Rgba(int width, int height, bool transparent)
	{
		byte[] pixels = new byte[width * height * 4];

		new Random(width * 31 + height).NextBytes(pixels);

		if (!transparent)
		{
			for (int i = 3; i < pixels.Length; i += 4)
				pixels[i] = 255;
		}

		return pixels;
	}

	private static byte[] Swapped(byte[] pixels)
	{
		byte[] swapped = new byte[pixels.Length];

		for (int i = 0; i < pixels.Length; i += 4)
		{
			swapped[i] = pixels[i + 2];
			swapped[i + 1] = pixels[i + 1];
			swapped[i + 2] = pixels[i];
			swapped[i + 3] = pixels[i + 3];
		}

		return swapped;
	}

	[TestMethod]
	[DynamicData(nameof(Cases))]
	public void EncodeBgra_ThePixelsOfTheSameImage_WritesTheFileThatTheRgbaEntryWrites(int width, int height, bool transparent, PngEncodeMode mode)
	{
		byte[] rgba = Rgba(width, height, transparent);
		var options = new PngEncodeOptions { Mode = mode };

		byte[] fromBgra = PngCodec.EncodeBgra(Swapped(rgba), width, height, options);
		byte[] fromRgba = PngCodec.Encode(new RasterImage(width, height, rgba), options);

		Assert.AreSequenceEqual(fromRgba, fromBgra);
	}

	[TestMethod]
	public void EncodeBgra_ThenDecode_ReturnsThePixelsInTheOrderRedGreenBlueAlpha()
	{
		byte[] bgra = [10, 20, 30, 40, 50, 60, 70, 80];

		RasterImage image = PngCodec.Decode(PngCodec.EncodeBgra(bgra, 2, 1)).GetImage();

		Assert.AreSequenceEqual(new byte[] { 30, 20, 10, 40, 70, 60, 50, 80 }, image.Pixels.ToArray());
	}

	[TestMethod]
	public void EncodeBgra_NoOptions_EqualsTheDefaultOptions()
	{
		byte[] bgra = Rgba(9, 9, true);

		Assert.AreSequenceEqual(PngCodec.EncodeBgra(bgra, 9, 9, PngEncodeOptions.Default), PngCodec.EncodeBgra(bgra, 9, 9));
	}

	[TestMethod]
	public void EncodeBgra_NullOptions_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => PngCodec.EncodeBgra(new byte[4], 1, 1, null!));

	[TestMethod]
	[DataRow(0, 1)]
	[DataRow(1, 0)]
	[DataRow(-1, 1)]
	[DataRow(16385, 1)]
	[DataRow(1, 16385)]
	public void EncodeBgra_ASizeOutsideItsRange_ThrowsArgumentOutOfRangeException(int width, int height) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PngCodec.EncodeBgra(new byte[4], width, height));

	[TestMethod]
	[DataRow(3)]
	[DataRow(5)]
	[DataRow(8)]
	public void EncodeBgra_PixelsOfTheWrongLength_ThrowsArgumentException(int length) =>
		Assert.ThrowsExactly<ArgumentException>(() => PngCodec.EncodeBgra(new byte[length], 1, 1));
}
