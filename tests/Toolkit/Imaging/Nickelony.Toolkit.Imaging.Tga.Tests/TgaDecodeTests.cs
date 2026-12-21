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

	private static void AssertPicture(RasterImage image, TgaKind kind, bool footer, string label)
	{
		Assert.AreEqual(TgaTestHelpers.Width, image.Width, label);
		Assert.AreEqual(TgaTestHelpers.Height, image.Height, label);

		for (int y = 0; y < image.Height; y++)
		{
			for (int x = 0; x < image.Width; x++)
				Assert.AreSequenceEqual(TgaTestHelpers.Expected(kind, x, y, footer), image.Pixels.Slice(((y * image.Width) + x) * 4, 4).ToArray(), $"{label} at {x},{y}");
		}
	}

	[TestMethod]
	[DynamicData(nameof(Corpus))]
	public void Decode_AFileOfTheCorpus_ReturnsThePictureInTheOrderOfTheImage(TgaKind kind, bool runLength, bool top, bool right, bool footer)
	{
		byte[] file = TgaTestHelpers.Build(kind, top, right, runLength, footer);

		AssertPicture(TgaCodec.Decode(file).GetImage(), kind, footer, $"{kind}, rle {runLength}, top {top}, right {right}, footer {footer}");
	}

	[TestMethod]
	[DynamicData(nameof(Corpus))]
	public void CanDecode_AFileOfTheCorpusWholeOrByItsHeader_ReturnsTrue(TgaKind kind, bool runLength, bool top, bool right, bool footer)
	{
		byte[] file = TgaTestHelpers.Build(kind, top, right, runLength, footer);

		Assert.IsTrue(TgaCodec.CanDecode(file), "the whole file");
		Assert.IsTrue(TgaCodec.CanDecode(file.AsSpan(0, TgaCodec.MinHeaderBytes)), "the header alone");
	}

	[TestMethod]
	public void Decode_AnIdentificationFieldBeforeTheColorMap_IsSkipped()
	{
		TgaKind kind = TgaKind.All[0];
		byte[] file = TgaTestHelpers.Build(kind, top: true, right: false, runLength: false, footer: false, idLength: 9);

		AssertPicture(TgaCodec.Decode(file).GetImage(), kind, footer: false, "id field");
	}

	[TestMethod]
	public void Decode_AColorMapThatStartsAtAnEntryAboveZero_ShiftsTheIndexes()
	{
		TgaKind kind = TgaKind.All[0];
		byte[] file = TgaTestHelpers.Build(kind, top: true, right: false, runLength: false, footer: false, firstEntry: 3);

		AssertPicture(TgaCodec.Decode(file).GetImage(), kind, footer: false, "first entry 3");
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
	public void Decode_A32BitFileWithAFooterButNoExtensionAreaWhoseDescriptorStatesNoAlpha_IsOpaqueWhateverTheFourthByteHolds()
	{
		byte[] file = TgaTestHelpers.Build(TgaKind.All.Single(kind => kind.Name == "true color at 32 bits without alpha bits"), top: true, right: false, runLength: false, footer: true);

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
	public void Decode_ADataThatEndsBeforeTheLastRunLengthPacket_IsIncompleteWithTheRestOpaqueBlack()
	{
		byte[] file = [0, 0, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 4, 0, 1, 0, 24, 0x20, 0x81, 1, 2, 3];

		RasterImage image = TgaCodec.Instance.DecodeIncomplete(file);

		Assert.AreSequenceEqual(new byte[] { 3, 2, 1, 255, 3, 2, 1, 255, 0, 0, 0, 255, 0, 0, 0, 255 }, image.Pixels.ToArray());
		Assert.AreEqual("The packets of the TGA file end before its last pixel.", TgaCodec.Decode(file).Message);
	}

	[TestMethod]
	public void Decode_ARunLengthFileCutAfterTheHeaderOfARun_KeepsThePixelsBeforeTheRun()
	{
		// One raw pixel, then a run of three whose pixel the cut took.
		byte[] file = [0, 0, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 4, 0, 1, 0, 24, 0x20, 0x00, 1, 2, 3, 0x82, 4];

		RasterImage image = TgaCodec.Instance.DecodeIncomplete(file);

		Assert.AreSequenceEqual(new byte[] { 3, 2, 1, 255, 0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255 }, image.Pixels.ToArray());
		Assert.AreEqual("A run of the TGA file is truncated.", TgaCodec.Decode(file).Message);
	}

	[TestMethod]
	public void Decode_ARunLengthFileCutInsideARawPacket_KeepsTheWholePixelsOfThePacket()
	{
		// A raw packet of four pixels, of which two and a byte of the third are left.
		byte[] file = [0, 0, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 4, 0, 1, 0, 24, 0x20, 0x03, 1, 2, 3, 4, 5, 6, 7];

		RasterImage image = TgaCodec.Instance.DecodeIncomplete(file);

		Assert.AreSequenceEqual(new byte[] { 3, 2, 1, 255, 6, 5, 4, 255, 0, 0, 0, 255, 0, 0, 0, 255 }, image.Pixels.ToArray());
		Assert.AreEqual("A raw packet of the TGA file is truncated.", TgaCodec.Decode(file).Message);
	}

	[TestMethod]
	public void Decode_ARawFileCutByOneByte_KeepsEveryPixelButTheLast()
	{
		TgaKind kind = TgaKind.All[6];
		byte[] file = TgaTestHelpers.Build(kind, top: true, right: false, runLength: false, footer: false);

		RasterImage image = TgaCodec.Instance.DecodeIncomplete(file[..^1]);

		for (int y = 0; y < TgaTestHelpers.Height; y++)
		{
			for (int x = 0; x < TgaTestHelpers.Width; x++)
			{
				bool last = x == TgaTestHelpers.Width - 1 && y == TgaTestHelpers.Height - 1;
				byte[] expected = last ? [0, 0, 0, 255] : TgaTestHelpers.Expected(kind, x, y, footer: false);

				Assert.AreSequenceEqual(expected, image.Pixels.Slice(((y * image.Width) + x) * 4, 4).ToArray(), $"at {x},{y}");
			}
		}

		Assert.AreEqual("The pixels of the TGA file are truncated.", TgaCodec.Decode(file[..^1]).Message);
	}

	[TestMethod]
	public void Decode_ABottomUpFileWithAlphaCutByTwoRows_KeepsItsBottomRowAndLeavesTheRestTransparent()
	{
		TgaKind kind = TgaKind.All[9];
		byte[] file = TgaTestHelpers.Build(kind, top: false, right: false, runLength: false, footer: false);

		RasterImage image = TgaCodec.Instance.DecodeIncomplete(file[..^(2 * TgaTestHelpers.Width * 4)]);

		for (int y = 0; y < TgaTestHelpers.Height; y++)
		{
			for (int x = 0; x < TgaTestHelpers.Width; x++)
			{
				byte[] expected = y == TgaTestHelpers.Height - 1 ? TgaTestHelpers.Expected(kind, x, y, footer: false) : [0, 0, 0, 0];

				Assert.AreSequenceEqual(expected, image.Pixels.Slice(((y * image.Width) + x) * 4, 4).ToArray(), $"at {x},{y}");
			}
		}
	}

	[TestMethod]
	public void Decode_AWholeFile_SucceedsWithNoMessage()
	{
		ImageDecodeResult result = TgaCodec.Decode(TgaTestHelpers.Build(TgaKind.All[6], top: true, right: false, runLength: true, footer: false));

		Assert.AreEqual(ImageDecodeOutcome.Succeeded, result.Outcome);
		Assert.IsTrue(result.HasImage);
		Assert.IsNull(result.Message);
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

	// Two pixels as blue, green, red, alpha: one with alpha 128 and one with alpha 0.
	private static readonly byte[] s_halfAndNone = [30, 20, 10, 128, 60, 50, 40, 0];

	[TestMethod]
	[DataRow(0)]
	[DataRow(1)]
	[DataRow(2)]
	public void Decode_AFooterWithAnAttributesTypeOfNoneOrUndefinedAndNoAlphaBits_IsOpaqueWhateverTheFourthByteHolds(int type)
	{
		RasterImage image = TgaCodec.Decode(TgaTestHelpers.BuildRow(s_halfAndNone, alphaBits: 0, attributesType: type)).GetImage();

		Assert.AreSequenceEqual(new byte[] { 10, 20, 30, 255, 40, 50, 60, 255 }, image.Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_AFileWithNoFooterAndFourthBytesThatAreAllZero_IsOpaque()
	{
		byte[] bgra = [30, 20, 10, 0, 60, 50, 40, 0];

		RasterImage image = TgaCodec.Decode(TgaTestHelpers.BuildRow(bgra, alphaBits: 0)).GetImage();

		Assert.AreSequenceEqual(new byte[] { 10, 20, 30, 255, 40, 50, 60, 255 }, image.Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_AFileWithNoFooterAndAFourthByteAboveZero_ReadsTheFourthByteAsStraightAlpha()
	{
		RasterImage image = TgaCodec.Decode(TgaTestHelpers.BuildRow(s_halfAndNone, alphaBits: 0)).GetImage();

		Assert.AreSequenceEqual(new byte[] { 10, 20, 30, 128, 40, 50, 60, 0 }, image.Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_AFileWithNoFooterAndAlphaBitsInTheDescriptor_TrustsTheDescriptor()
	{
		byte[] bgra = [30, 20, 10, 0, 60, 50, 40, 0];

		RasterImage image = TgaCodec.Decode(TgaTestHelpers.BuildRow(bgra, alphaBits: 8)).GetImage();

		Assert.AreSequenceEqual(new byte[] { 10, 20, 30, 0, 40, 50, 60, 0 }, image.Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_AFooterWithAnAttributesTypeOfNoneAndAlphaBitsInTheDescriptor_TrustsTheDescriptor()
	{
		byte[] bgra = [30, 20, 10, 0, 60, 50, 40, 0];

		RasterImage image = TgaCodec.Decode(TgaTestHelpers.BuildRow(bgra, alphaBits: 8, attributesType: 0)).GetImage();

		Assert.AreSequenceEqual(new byte[] { 10, 20, 30, 0, 40, 50, 60, 0 }, image.Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_AttributesTypeThree_ReadsStraightAlphaWhateverTheDescriptorSays()
	{
		byte[] bgra = [30, 20, 10, 0, 60, 50, 40, 200];

		RasterImage image = TgaCodec.Decode(TgaTestHelpers.BuildRow(bgra, alphaBits: 0, attributesType: 3)).GetImage();

		Assert.AreSequenceEqual(new byte[] { 10, 20, 30, 0, 40, 50, 60, 200 }, image.Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_AttributesTypeFour_UnpremultipliesTheColors()
	{
		// A color of 100, 50, 0 at an alpha of 128 is stored as 50, 25, 0, and a pixel with no alpha has no color.
		byte[] bgra = [0, 25, 50, 128, 9, 9, 9, 0, 0, 255, 255, 255];

		RasterImage image = TgaCodec.Decode(TgaTestHelpers.BuildRow(bgra, alphaBits: 8, attributesType: 4)).GetImage();

		Assert.AreSequenceEqual(new byte[] { 100, 50, 0, 128, 0, 0, 0, 0, 255, 255, 0, 255 }, image.Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_AnExtensionOffsetThatPointsOutsideTheFile_FallsBackToTheDescriptor()
	{
		byte[] file = TgaTestHelpers.BuildRow(s_halfAndNone, alphaBits: 0, attributesType: 3, extensionOffsetShift: 100000);

		Assert.AreSequenceEqual(new byte[] { 10, 20, 30, 255, 40, 50, 60, 255 }, TgaCodec.Decode(file).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_AnExtensionAreaOfTheWrongLength_FallsBackToTheDescriptor()
	{
		byte[] file = TgaTestHelpers.BuildRow(s_halfAndNone, alphaBits: 0, attributesType: 3, extensionLength: 400);

		Assert.AreSequenceEqual(new byte[] { 10, 20, 30, 255, 40, 50, 60, 255 }, TgaCodec.Decode(file).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void CanDecode_AColorMapThatStartsAtALaterEntry_ReturnsTrueByTheHeader()
	{
		byte[] file = TgaTestHelpers.Build(TgaKind.All[0], top: true, right: false, runLength: false, footer: false, firstEntry: 20);

		Assert.IsTrue(TgaCodec.CanDecode(file.AsSpan(0, 18)));
	}

	[TestMethod]
	public void CanDecode_ATrueColorHeaderWithAnEmptyColorMap_ReturnsTrueByTheHeader()
	{
		byte[] header = TgaTestHelpers.Build(TgaKind.All[6], top: true, right: false, runLength: false, footer: false)[..18];

		header[1] = 1;

		Assert.IsTrue(TgaCodec.CanDecode(header));
	}

	[TestMethod]
	public void CanDecode_AColorMappedHeaderWithAnEmptyColorMap_ReturnsFalse()
	{
		byte[] header = TgaTestHelpers.Build(TgaKind.All[0], top: true, right: false, runLength: false, footer: false)[..18];

		BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(5), 0);

		Assert.IsFalse(TgaCodec.CanDecode(header));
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
