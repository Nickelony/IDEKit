using System.Buffers.Binary;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the ICNS entries the encoder writes, the PNG and run-length entries the decoder reads, and the entries
/// it reports.
/// </summary>
[TestClass]
public sealed class IcnsCodecTests
{
	private static readonly int[] s_allSizes = [16, 32, 64, 128, 256, 512, 1024];

	private static IconImageSet Icon(params int[] sizes) => new(sizes.Select(size => IconImage.FromPng(IcnsTestHelpers.Pattern(size, size))));

	private static byte[] Plane(RasterImage image, int channel) =>
		[.. Enumerable.Range(0, image.Width * image.Height).Select(i => image.Pixels.Span[(i * 4) + channel])];

	[TestMethod]
	public void SupportedSizes_AreTheSevenPngSizes() => Assert.AreSequenceEqual(s_allSizes, [.. IcnsCodec.SupportedSizes]);

	[TestMethod]
	public void Encode_EverySupportedSize_WritesTheTypesOfThatSize()
	{
		List<(string Type, byte[] Data)> entries = IcnsTestHelpers.Parse(IcnsCodec.Encode(Icon(s_allSizes)));

		Assert.AreSequenceEqual(
			["icp4", "icp5", "ic11", "icp6", "ic12", "ic07", "ic08", "ic13", "ic09", "ic14", "ic10"],
			[.. entries.Select(entry => entry.Type)]
		);
	}

	[TestMethod]
	public void Encode_ThenDecode_ReturnsEverySizeWithItsPixels()
	{
		IcnsDecodeResult result = IcnsCodec.Decode(IcnsCodec.Encode(Icon(s_allSizes)));

		Assert.AreSequenceEqual(s_allSizes, [.. result.Images.Select(image => image.Width)]);
		Assert.IsEmpty(result.SkippedTypes);

		foreach (IconImage image in result.Images)
		{
			Assert.IsTrue(image.IsPng);

			Assert.AreSequenceEqual(
				IcnsTestHelpers.Pattern(image.Width, image.Width).Pixels.ToArray(),
				image.Decode().Pixels.ToArray(),
				$"{image.Width} pixels"
			);
		}
	}

	[TestMethod]
	public void Encode_APngImage_IsCopiedUnchanged()
	{
		IconImageSet icon = Icon(256);
		List<(string Type, byte[] Data)> entries = IcnsTestHelpers.Parse(IcnsCodec.Encode(icon));

		Assert.AreSequenceEqual(icon[0].Data.ToArray(), entries.First(entry => entry.Type == "ic08").Data);
		Assert.AreSequenceEqual(icon[0].Data.ToArray(), entries.First(entry => entry.Type == "ic13").Data);
	}

	[TestMethod]
	public void Encode_ABitmapImage_IsConvertedToPng()
	{
		RasterImage raster = IcnsTestHelpers.Pattern(32, 3);
		var icon = new IconImageSet([IconImage.FromBitmap(raster)]);

		List<(string Type, byte[] Data)> entries = IcnsTestHelpers.Parse(IcnsCodec.Encode(icon));

		Assert.AreSequenceEqual(raster.Pixels.ToArray(), PngCodec.Decode(entries.First(entry => entry.Type == "icp5").Data).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_TwoImagesOfOneSize_WritesTheDeeperOne()
	{
		RasterImage shallow = IcnsTestHelpers.Pattern(16, 1);
		RasterImage deep = IcnsTestHelpers.Pattern(16, 2);

		var icon = new IconImageSet([new IconImage(width: 16, height: 16, bitsPerPixel: 8, data: PngCodec.Encode(shallow)), IconImage.FromPng(deep)]);

		byte[] data = IcnsTestHelpers.Parse(IcnsCodec.Encode(icon)).First(entry => entry.Type == "icp4").Data;

		Assert.AreSequenceEqual(deep.Pixels.ToArray(), PngCodec.Decode(data).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_ASizeTheFormatLacks_ThrowsArgumentException() => Assert.ThrowsExactly<ArgumentException>(() => IcnsCodec.Encode(Icon(48)));

	[TestMethod]
	public void Encode_ANonSquareImage_ThrowsArgumentException()
	{
		var icon = new IconImageSet([new IconImage(width: 32, height: 16, bitsPerPixel: 32, data: new byte[] { 1 })]);
		Assert.ThrowsExactly<ArgumentException>(() => IcnsCodec.Encode(icon));
	}

	[TestMethod]
	public void Encode_APngOfAnotherSizeThanTheImageStates_ThrowsInvalidData()
	{
		var icon = new IconImageSet([new IconImage(width: 32, height: 32, bitsPerPixel: 32, data: PngCodec.Encode(IcnsTestHelpers.Pattern(16, 0)))]);
		Assert.ThrowsExactly<InvalidDataException>(() => IcnsCodec.Encode(icon));
	}

	[TestMethod]
	public void Encode_AnImageOfGarbageBytes_ThrowsInvalidDataNamingTheSize()
	{
		var icon = new IconImageSet([new IconImage(width: 16, height: 16, bitsPerPixel: 32, data: new byte[] { 1, 2, 3, 4, 5 })]);

		InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() => IcnsCodec.Encode(icon));

		Assert.Contains("16 pixels", exception.Message);
	}

	[TestMethod]
	public void Encode_APngWhoseDataIsCut_ThrowsInvalidData()
	{
		byte[] png = PngCodec.Encode(IcnsTestHelpers.Pattern(32, 4));
		var icon = new IconImageSet([new IconImage(width: 32, height: 32, bitsPerPixel: 32, data: png.AsMemory()[..^30])]);

		Assert.ThrowsExactly<InvalidDataException>(() => IcnsCodec.Encode(icon));
	}

	[TestMethod]
	public void Encode_ANullSet_ThrowsArgumentNull() => Assert.ThrowsExactly<ArgumentNullException>(() => IcnsCodec.Encode(null!));

	[TestMethod]
	public void Decode_ThePngEntriesOfOneSize_ReturnOneImage()
	{
		byte[] png = PngCodec.Encode(IcnsTestHelpers.Pattern(32, 9));
		byte[] file = IcnsTestHelpers.Build(("icp5", png), ("ic11", png));

		IcnsDecodeResult result = IcnsCodec.Decode(file);

		Assert.HasCount(1, result.Images);
		Assert.AreEqual(32, result.Images[0].Width);
	}

	[TestMethod]
	public void Decode_ARunLengthRgbEntryWithAMask_ReturnsThePixels()
	{
		RasterImage expected = IcnsTestHelpers.Pattern(16, 5);

		byte[] rgb =
		[
			.. IcnsTestHelpers.Rle(Plane(expected, 0)),
			.. IcnsTestHelpers.Rle(Plane(expected, 1)),
			.. IcnsTestHelpers.Rle(Plane(expected, 2)),
		];

		byte[] file = IcnsTestHelpers.Build(("is32", rgb), ("s8mk", Plane(expected, 3)));

		IcnsDecodeResult result = IcnsCodec.Decode(file);

		Assert.AreSequenceEqual(expected.Pixels.ToArray(), result.Images[0].Decode().Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_TheLargestRunLengthEntry_SkipsItsFourByteHeader()
	{
		RasterImage expected = IcnsTestHelpers.Pattern(128, 2);

		byte[] rgb =
		[
			0,
			0,
			0,
			0,
			.. IcnsTestHelpers.Rle(Plane(expected, 0)),
			.. IcnsTestHelpers.Rle(Plane(expected, 1)),
			.. IcnsTestHelpers.Rle(Plane(expected, 2)),
		];

		byte[] file = IcnsTestHelpers.Build(("it32", rgb), ("t8mk", Plane(expected, 3)));

		Assert.AreSequenceEqual(expected.Pixels.ToArray(), IcnsCodec.Decode(file).Images[0].Decode().Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_ARunLengthRgbEntryWithoutAMask_IsOpaque()
	{
		RasterImage pattern = IcnsTestHelpers.Pattern(32, 4);

		byte[] rgb =
		[
			.. IcnsTestHelpers.Rle(Plane(pattern, 0)),
			.. IcnsTestHelpers.Rle(Plane(pattern, 1)),
			.. IcnsTestHelpers.Rle(Plane(pattern, 2)),
		];

		RasterImage decoded = IcnsCodec.Decode(IcnsTestHelpers.Build(("il32", rgb))).Images[0].Decode();

		Assert.IsTrue(Plane(decoded, 3).All(alpha => alpha == 255));
		Assert.AreSequenceEqual(Plane(pattern, 1), Plane(decoded, 1));
	}

	[TestMethod]
	public void Decode_AnArgbEntry_ReturnsThePixels()
	{
		RasterImage expected = IcnsTestHelpers.Pattern(16, 8);

		byte[] argb =
		[
			.. "ARGB"u8.ToArray(),
			.. IcnsTestHelpers.Rle(Plane(expected, 3)),
			.. IcnsTestHelpers.Rle(Plane(expected, 0)),
			.. IcnsTestHelpers.Rle(Plane(expected, 1)),
			.. IcnsTestHelpers.Rle(Plane(expected, 2)),
		];

		Assert.AreSequenceEqual(
			expected.Pixels.ToArray(),
			IcnsCodec.Decode(IcnsTestHelpers.Build(("ic04", argb))).Images[0].Decode().Pixels.ToArray()
		);
	}

	[TestMethod]
	public void Decode_APngEntryAndARunLengthEntryOfOneSize_KeepsThePngEntry()
	{
		RasterImage pngPixels = IcnsTestHelpers.Pattern(16, 1);
		RasterImage runLengthPixels = IcnsTestHelpers.Pattern(16, 99);

		byte[] rgb =
		[
			.. IcnsTestHelpers.Rle(Plane(runLengthPixels, 0)),
			.. IcnsTestHelpers.Rle(Plane(runLengthPixels, 1)),
			.. IcnsTestHelpers.Rle(Plane(runLengthPixels, 2)),
		];

		byte[] file = IcnsTestHelpers.Build(("is32", rgb), ("icp4", PngCodec.Encode(pngPixels)));

		Assert.AreSequenceEqual(pngPixels.Pixels.ToArray(), IcnsCodec.Decode(file).Images[0].Decode().Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_AJpeg2000Entry_IsReportedAndTheOtherEntriesStillRead()
	{
		byte[] jpeg2000 = [0, 0, 0, 0x0C, 0x6A, 0x50, 0x20, 0x20, 0x0D, 0x0A, 0x87, 0x0A, 1, 2, 3];
		byte[] file = IcnsTestHelpers.Build(("ic07", jpeg2000), ("icp4", PngCodec.Encode(IcnsTestHelpers.Pattern(16, 1))), ("ic07", jpeg2000));

		IcnsDecodeResult result = IcnsCodec.Decode(file);

		Assert.HasCount(1, result.Images);
		Assert.AreSequenceEqual(["ic07"], [.. result.SkippedTypes]);
	}

	[TestMethod]
	public void Decode_AOneBitIconEntry_IsReported()
	{
		byte[] file = IcnsTestHelpers.Build(("ICN#", new byte[256]), ("icp4", PngCodec.Encode(IcnsTestHelpers.Pattern(16, 1))));
		Assert.AreSequenceEqual(["ICN#"], [.. IcnsCodec.Decode(file).SkippedTypes]);
	}

	[TestMethod]
	public void Decode_ADamagedRunLengthEntry_IsReportedInsteadOfFailingTheFile()
	{
		byte[] file = IcnsTestHelpers.Build(("is32", [5, 1, 2]), ("icp4", PngCodec.Encode(IcnsTestHelpers.Pattern(16, 1))));

		IcnsDecodeResult result = IcnsCodec.Decode(file);

		Assert.HasCount(1, result.Images);
		Assert.AreSequenceEqual(["is32"], [.. result.SkippedTypes]);
	}

	[TestMethod]
	public void Decode_TheTableOfContentsAndTheDescriptiveEntries_AreIgnored()
	{
		byte[] file = IcnsTestHelpers.Build(
			("TOC ", new byte[16]),
			("icnV", new byte[4]),
			("icp4", PngCodec.Encode(IcnsTestHelpers.Pattern(16, 1))),
			("name", new byte[8])
		);

		IcnsDecodeResult result = IcnsCodec.Decode(file);

		Assert.HasCount(1, result.Images);
		Assert.IsEmpty(result.SkippedTypes);
	}

	[TestMethod]
	public void Decode_AFileWithNoReadableImage_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => IcnsCodec.Decode(IcnsTestHelpers.Build(("ICN#", new byte[256]))));

	[TestMethod]
	public void Decode_BytesThatAreNoIcnsFile_ThrowsInvalidData() => Assert.ThrowsExactly<InvalidDataException>(() => IcnsCodec.Decode(new byte[40]));

	[TestMethod]
	public void Decode_AnEntryThatReachesPastTheFile_ThrowsInvalidData()
	{
		byte[] file = IcnsTestHelpers.Build(("icp4", PngCodec.Encode(IcnsTestHelpers.Pattern(16, 1))));
		BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(12), 100_000);

		Assert.ThrowsExactly<InvalidDataException>(() => IcnsCodec.Decode(file));
	}

	[TestMethod]
	public void Decode_AFileShorterThanItsHeaderSays_ThrowsInvalidData()
	{
		byte[] file = IcnsTestHelpers.Build(("icp4", PngCodec.Encode(IcnsTestHelpers.Pattern(16, 1))));
		Assert.ThrowsExactly<InvalidDataException>(() => IcnsCodec.Decode(file.AsSpan(0, file.Length - 5)));
	}

	[TestMethod]
	[DataRow(0x80000000u, 1u)]
	[DataRow(0xFFFFFFFFu, 0xFFFFFFFFu)]
	[DataRow(1u, 0x80000000u)]
	public void Decode_APngEntryWhoseHeaderStatesAnImpossibleSize_IsReportedInsteadOfFailingTheFile(uint width, uint height)
	{
		byte[] file = IcnsTestHelpers.Build(
			("icp5", PngTestHelpers.HeaderOnly(width, height)),
			("icp4", PngCodec.Encode(IcnsTestHelpers.Pattern(16, 1)))
		);

		IcnsDecodeResult result = IcnsCodec.Decode(file);

		Assert.HasCount(1, result.Images);
		Assert.AreSequenceEqual(["icp5"], [.. result.SkippedTypes]);
	}

	[TestMethod]
	public void Decode_ADecompressionBombInAPngEntry_IsReportedWithoutDecodingIt()
	{
		byte[] file = IcnsTestHelpers.Build(("icp5", PngTestHelpers.DecompressionBomb()), ("icp4", PngCodec.Encode(IcnsTestHelpers.Pattern(16, 1))));

		long before = GC.GetAllocatedBytesForCurrentThread();

		IcnsDecodeResult result = IcnsCodec.Decode(file);

		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.AreSequenceEqual(["icp5"], [.. result.SkippedTypes]);
		Assert.IsLessThan(4L << 20, allocated, $"The decoder allocated {allocated:N0} bytes.");
	}

	[TestMethod]
	public void Decode_APngEntryOfAnotherSizeThanItsType_IsReported()
	{
		byte[] file = IcnsTestHelpers.Build(
			("icp5", PngCodec.Encode(IcnsTestHelpers.Pattern(16, 1))),
			("icp4", PngCodec.Encode(IcnsTestHelpers.Pattern(16, 1)))
		);

		Assert.AreSequenceEqual(["icp5"], [.. IcnsCodec.Decode(file).SkippedTypes]);
	}
}
