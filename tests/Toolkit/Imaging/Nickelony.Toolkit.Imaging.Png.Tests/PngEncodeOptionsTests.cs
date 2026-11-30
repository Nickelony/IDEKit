using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Nickelony.Toolkit.Imaging.Png.Tests;

/// <summary>Covers the options of a PNG encode: the defaults, the validation of the mode, and the effect of each mode on the file.</summary>
[TestClass]
public sealed class PngEncodeOptionsTests
{
	private static RasterImage Gradient(int width, int height, bool transparent)
	{
		byte[] pixels = new byte[width * height * 4];

		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				int offset = (y * width + x) * 4;

				pixels[offset] = (byte)(x * 3 + y);
				pixels[offset + 1] = (byte)(y * 5 + (x ^ y));
				pixels[offset + 2] = (byte)(x * 7 - y * 2);
				pixels[offset + 3] = transparent ? (byte)(255 - (x + y) % 200) : (byte)255;
			}
		}

		return new RasterImage(width, height, pixels);
	}

	/// <summary>The filter type byte that begins each row of the inflated image data of an 8-bit PNG.</summary>
	private static byte[] RowFilters(byte[] png, int height)
	{
		using var data = new MemoryStream();
		int position = 8;

		while (position < png.Length)
		{
			int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(position));
			string type = Encoding.ASCII.GetString(png, position + 4, 4);

			if (type == "IDAT")
				data.Write(png, position + 8, length);

			position += 12 + length;
		}

		data.Position = 0;

		using var inflater = new ZLibStream(data, CompressionMode.Decompress);
		using var inflated = new MemoryStream();

		inflater.CopyTo(inflated);

		byte[] raw = inflated.ToArray();

		Assert.AreEqual(0, raw.Length % height);

		int rowLength = raw.Length / height;

		return [.. Enumerable.Range(0, height).Select(y => raw[y * rowLength])];
	}

	[TestMethod]
	public void Default_Mode_IsSmallest() => Assert.AreEqual(PngEncodeMode.Smallest, PngEncodeOptions.Default.Mode);

	[TestMethod]
	public void Mode_ANumberThatIsNoMember_ThrowsArgumentOutOfRangeException() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PngEncodeOptions { Mode = (PngEncodeMode)7 });

	[TestMethod]
	public void Encode_NullOptions_ThrowsArgumentNullException() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => PngCodec.Encode(Gradient(2, 2, false), null!));

	[TestMethod]
	[DataRow(1, 1, false)]
	[DataRow(1, 7, true)]
	[DataRow(3, 1, false)]
	[DataRow(5, 5, true)]
	[DataRow(16, 16, false)]
	[DataRow(17, 9, true)]
	[DataRow(64, 33, false)]
	[DataRow(129, 20, true)]
	public void Encode_FastMode_RoundTripsThePixels(int width, int height, bool transparent)
	{
		RasterImage image = Gradient(width, height, transparent);

		byte[] png = PngCodec.Encode(image, new PngEncodeOptions { Mode = PngEncodeMode.Fast });

		Assert.AreSequenceEqual(image.Pixels.ToArray(), PngCodec.Decode(png).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_FastMode_FiltersEveryRowWithSub()
	{
		byte[] png = PngCodec.Encode(Gradient(40, 12, true), new PngEncodeOptions { Mode = PngEncodeMode.Fast });

		Assert.IsTrue(RowFilters(png, 12).All(filter => filter == 1));
	}

	[TestMethod]
	public void Encode_SmallestMode_MixesFiltersAcrossRowsOfAVariedImage()
	{
		var random = new Random(5);
		byte[] pixels = new byte[32 * 64 * 4];

		random.NextBytes(pixels);

		for (int y = 0; y < 64; y++)
		{
			for (int x = 0; x < 32; x++)
			{
				int offset = (y * 32 + x) * 4;

				pixels[offset + 3] = 255;

				if (y % 4 == 0)
					pixels[offset] = pixels[offset + 1] = pixels[offset + 2] = (byte)(y + x / 4);
			}
		}

		byte[] png = PngCodec.Encode(new RasterImage(32, 64, pixels));

		Assert.IsGreaterThan(1, RowFilters(png, 64).Distinct().Count());
	}

	[TestMethod]
	public void Encode_ASmoothImage_SmallestIsNoLargerThanFast()
	{
		RasterImage image = Gradient(128, 128, false);

		int smallest = PngCodec.Encode(image, new PngEncodeOptions { Mode = PngEncodeMode.Smallest }).Length;
		int fast = PngCodec.Encode(image, new PngEncodeOptions { Mode = PngEncodeMode.Fast }).Length;

		Assert.IsLessThanOrEqualTo(fast, smallest);
	}

	[TestMethod]
	public void Encode_NoOptions_EqualsTheDefaultOptions()
	{
		RasterImage image = Gradient(20, 20, true);

		Assert.AreSequenceEqual(PngCodec.Encode(image, PngEncodeOptions.Default), PngCodec.Encode(image));
	}
}
