using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Tga.Tests;

/// <summary>
/// Covers the decoder against a corpus of files that the tests generate: every image type, depth and origin, run-length
/// coded or not, with and without the version 2 footer.
/// </summary>
[TestClass]
public sealed class TgaDecodeTests
{
	public static IEnumerable<object[]> Corpus()
	{
		foreach (TgaKind kind in TgaKind.All)
		{
			foreach (bool runLength in new[] { false, true })
			{
				foreach ((bool top, bool right) in new[] { (false, false), (true, false), (false, true), (true, true) })
				{
					foreach (bool footer in new[] { false, true })
						yield return [kind, runLength, top, right, footer];
				}
			}
		}
	}

	private static void AssertPicture(RasterImage image, TgaKind kind, string label)
	{
		Assert.AreEqual(TgaTestHelpers.Width, image.Width, label);
		Assert.AreEqual(TgaTestHelpers.Height, image.Height, label);

		for (int y = 0; y < image.Height; y++)
		{
			for (int x = 0; x < image.Width; x++)
				Assert.AreSequenceEqual(TgaTestHelpers.Expected(kind, x, y), image.Pixels.Slice(((y * image.Width) + x) * 4, 4).ToArray(), $"{label} at {x},{y}");
		}
	}

	[TestMethod]
	[DynamicData(nameof(Corpus))]
	public void Decode_AFileOfTheCorpus_ReturnsThePictureInTheOrderOfTheImage(TgaKind kind, bool runLength, bool top, bool right, bool footer)
	{
		byte[] file = TgaTestHelpers.Build(kind, top, right, runLength, footer);

		AssertPicture(TgaCodec.Decode(file).GetImage(), kind, $"{kind}, rle {runLength}, top {top}, right {right}, footer {footer}");
	}

	[TestMethod]
	[DynamicData(nameof(Corpus))]
	public void CanDecode_AFileOfTheCorpusWholeOrByItsHeader_ReturnsTrue(TgaKind kind, bool runLength, bool top, bool right, bool footer)
	{
		byte[] file = TgaTestHelpers.Build(kind, top, right, runLength, footer);

		Assert.IsTrue(TgaCodec.CanDecode(file), "the whole file");
		Assert.IsTrue(TgaCodec.CanDecode(file.AsSpan(0, TgaCodec.MinHeaderLength)), "the header alone");
	}

	[TestMethod]
	public void Decode_AnIdentificationFieldBeforeTheColorMap_IsSkipped()
	{
		TgaKind kind = TgaKind.All[0];
		byte[] file = TgaTestHelpers.Build(kind, top: true, right: false, runLength: false, footer: false, idLength: 9);

		AssertPicture(TgaCodec.Decode(file).GetImage(), kind, "id field");
	}

	[TestMethod]
	public void Decode_AColorMapThatStartsAtAnEntryAboveZero_ShiftsTheIndexes()
	{
		TgaKind kind = TgaKind.All[0];
		byte[] file = TgaTestHelpers.Build(kind, top: true, right: false, runLength: false, footer: false, firstEntry: 3);

		AssertPicture(TgaCodec.Decode(file).GetImage(), kind, "first entry 3");
	}

	[TestMethod]
	public void Decode_APixelThatNamesAColorBelowTheFirstEntry_ThrowsInvalidData()
	{
		byte[] file = TgaTestHelpers.Build(TgaKind.All[0], top: true, right: false, runLength: false, footer: false, firstEntry: 3);

		file[^1] = 2;

		Assert.ThrowsExactly<InvalidDataException>(() => TgaCodec.Decode(file));
	}

	[TestMethod]
	public void Decode_APixelThatNamesAColorPastTheMap_ThrowsInvalidData()
	{
		byte[] file = TgaTestHelpers.Build(TgaKind.All[0], top: true, right: false, runLength: false, footer: false);

		file[^1] = 200;

		Assert.ThrowsExactly<InvalidDataException>(() => TgaCodec.Decode(file));
	}

	[TestMethod]
	public void Decode_A32BitFileWhoseDescriptorStatesNoAlpha_IsOpaqueWhateverTheFourthByteHolds()
	{
		byte[] file = TgaTestHelpers.Build(TgaKind.All.Single(kind => kind.Name == "true color at 32 bits without alpha bits"), top: true, right: false, runLength: false, footer: false);

		RasterImage image = TgaCodec.Decode(file).GetImage();

		for (int i = 3; i < image.Pixels.Length; i += 4)
			Assert.AreEqual(255, image.Pixels.Span[i]);
	}

	[TestMethod]
	public void Decode_ARunLengthPacketThatCrossesTheEndOfARow_FillsTheNextRow()
	{
		// Four pixels in a row of two, then the rest of the picture: one run of four, one run of two.
		byte[] file =
		[
			0, 0, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 3, 0, 24, 0x20,
			0x83, 1, 2, 3,
			0x81, 4, 5, 6,
		];

		RasterImage image = TgaCodec.Decode(file).GetImage();

		Assert.AreEqual(2, image.Width);
		Assert.AreEqual(3, image.Height);
		Assert.AreSequenceEqual(new byte[] { 3, 2, 1, 255 }, image.Pixels.Slice(3 * 4, 4).ToArray());
		Assert.AreSequenceEqual(new byte[] { 6, 5, 4, 255 }, image.Pixels.Slice(4 * 4, 4).ToArray());
	}

	[TestMethod]
	public void Decode_ARunLengthPacketThatReachesPastTheLastPixel_IsCutThere()
	{
		byte[] file = [0, 0, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 1, 0, 24, 0x20, 0xFF, 1, 2, 3];

		RasterImage image = TgaCodec.Decode(file).GetImage();

		Assert.AreEqual(2, image.Width);
		Assert.AreSequenceEqual(new byte[] { 3, 2, 1, 255, 3, 2, 1, 255 }, image.Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_ADataThatEndsBeforeTheLastRunLengthPacket_ThrowsInvalidData()
	{
		byte[] file = [0, 0, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 4, 0, 1, 0, 24, 0x20, 0x81, 1, 2, 3];

		Assert.ThrowsExactly<InvalidDataException>(() => TgaCodec.Decode(file));
	}

	[TestMethod]
	public void Decode_BytesThatHoldNoTgaHeader_ReturnsUnrecognized() =>
		Assert.AreEqual(ImageDecodeOutcome.Unrecognized, TgaCodec.Decode(new byte[40]).Outcome);

	[TestMethod]
	public void Decode_AColorMapThatRunsPastTheData_ThrowsInvalidData()
	{
		byte[] file = TgaTestHelpers.Build(TgaKind.All[0], top: true, right: false, runLength: false, footer: false);

		Assert.ThrowsExactly<InvalidDataException>(() => TgaCodec.Decode(file.AsSpan(0, 20)));
	}

	[TestMethod]
	public void Decode_AnImageWithMorePixelsThanTheBound_ReturnsTooLargeWithTheSize()
	{
		byte[] file = TgaTestHelpers.Build(TgaKind.All[6], top: true, right: false, runLength: false, footer: false);

		ImageDecodeResult result = TgaCodec.Decode(file, new ImageDecodeOptions { MaxPixels = 14 });

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, result.Outcome);
		Assert.AreEqual((TgaTestHelpers.Width, TgaTestHelpers.Height), (result.Width, result.Height));
		Assert.AreEqual(TgaTestHelpers.Width, TgaCodec.Decode(file, new ImageDecodeOptions { MaxPixels = 15 }).GetImage().Width);
	}

	[TestMethod]
	public void Decode_ASideAboveTheMaximum_ReturnsTooLargeWhateverTheBound()
	{
		byte[] file = TgaTestHelpers.Build(TgaKind.All[6], top: true, right: false, runLength: false, footer: false);

		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(12), (ushort)(RasterImage.MaxSize + 1));

		ImageDecodeResult result = TgaCodec.Decode(file, new ImageDecodeOptions { MaxPixels = int.MaxValue });

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, result.Outcome);
		Assert.AreEqual(RasterImage.MaxSize + 1, result.Width);
	}

	[TestMethod]
	public void Decode_AHeaderThatClaimsAHugeImageWithNoData_IsRefusedBeforeAnythingIsAllocated()
	{
		byte[] file = TgaTestHelpers.Build(TgaKind.All[6], top: true, right: false, runLength: false, footer: false);

		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(12), (ushort)RasterImage.MaxSize);
		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(14), (ushort)RasterImage.MaxSize);

		long before = GC.GetAllocatedBytesForCurrentThread();

		Assert.ThrowsExactly<InvalidDataException>(() => TgaCodec.Decode(file, new ImageDecodeOptions { MaxPixels = int.MaxValue }));

		Assert.IsLessThan(1L << 20, GC.GetAllocatedBytesForCurrentThread() - before);
	}

	[TestMethod]
	public void Decode_ARunLengthHeaderThatClaimsAHugeImageWithLittleData_IsRefusedBeforeAnythingIsAllocated()
	{
		byte[] file = TgaTestHelpers.Build(TgaKind.All[6], top: true, right: false, runLength: true, footer: false);

		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(12), (ushort)RasterImage.MaxSize);
		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(14), (ushort)RasterImage.MaxSize);

		long before = GC.GetAllocatedBytesForCurrentThread();

		Assert.ThrowsExactly<InvalidDataException>(() => TgaCodec.Decode(file, new ImageDecodeOptions { MaxPixels = int.MaxValue }));

		Assert.IsLessThan(1L << 20, GC.GetAllocatedBytesForCurrentThread() - before);
	}

	[TestMethod]
	[DataRow(1, 16, DisplayName = "a color-mapped file with 16-bit indexes")]
	[DataRow(2, 8, DisplayName = "a true-color file of 8 bits")]
	[DataRow(3, 32, DisplayName = "a grayscale file of 32 bits")]
	public void Decode_ALayoutThatThisDecoderDoesNotRead_ReturnsUnsupportedWithTheSize(int imageType, int depth)
	{
		byte[] file = TgaTestHelpers.Build(TgaKind.All[0], top: true, right: false, runLength: false, footer: false);

		file[2] = (byte)imageType;
		file[16] = (byte)depth;

		ImageDecodeResult result = TgaCodec.Decode(file);

		Assert.AreEqual(ImageDecodeOutcome.Unsupported, result.Outcome);
		Assert.AreEqual(TgaTestHelpers.Width, result.Width);
	}

	[TestMethod]
	public void Decode_AColorMapWhoseEntriesAreEightBits_ReturnsUnsupported()
	{
		byte[] file = TgaTestHelpers.Build(TgaKind.All[0], top: true, right: false, runLength: false, footer: false);

		file[7] = 8;

		Assert.AreEqual(ImageDecodeOutcome.Unsupported, TgaCodec.Decode(file).Outcome);
	}

	[TestMethod]
	public void Decode_AFileWithTheFooterButAnImageTypeOfNone_ReturnsUnsupported()
	{
		byte[] file = TgaTestHelpers.Build(TgaKind.All[6], top: true, right: false, runLength: false, footer: true);

		file[2] = 0;

		Assert.AreEqual(ImageDecodeOutcome.Unsupported, TgaCodec.Decode(file).Outcome);
	}

	[TestMethod]
	public void Decode_AFileWithTheFooterButASizeOfNoPixel_ThrowsInvalidData()
	{
		byte[] file = TgaTestHelpers.Build(TgaKind.All[6], top: true, right: false, runLength: false, footer: true);

		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(12), 0);

		Assert.ThrowsExactly<InvalidDataException>(() => TgaCodec.Decode(file));
	}
}
