using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Png.Tests;

/// <summary>
/// Covers the PNG decoder against files other encoders wrote and against built files of every layout, and the encoder
/// by round trip.
/// </summary>
[TestClass]
public sealed class PngCodecTests
{
	public static IEnumerable<object[]> WicCases => WicPngTestHelpers.Cases();

	public static IEnumerable<object[]> LayoutCases()
	{
		int[][] layouts =
		[
			[0, 1],
			[0, 2],
			[0, 4],
			[0, 8],
			[0, 16],
			[2, 8],
			[2, 16],
			[3, 1],
			[3, 2],
			[3, 4],
			[3, 8],
			[4, 8],
			[4, 16],
			[6, 8],
			[6, 16],
		];

		foreach (int[] layout in layouts)
		{
			yield return new object[] { layout[0], layout[1], false };
			yield return new object[] { layout[0], layout[1], true };
		}
	}

	private static byte[] Rgba(params byte[] values) => values;

	[TestMethod]
	[DynamicData(nameof(WicCases))]
	public void Decode_AFileTheWindowsImagingComponentWrote_ReturnsTheExpectedPixels(string name, byte[] png, byte[] expected, int width, int height)
	{
		RasterImage image = PngCodec.Decode(png).GetImage();

		Assert.AreEqual(width, image.Width, name);
		Assert.AreEqual(height, image.Height, name);
		Assert.AreSequenceEqual(expected, image.Pixels.ToArray(), name);
	}

	[TestMethod]
	[DynamicData(nameof(LayoutCases))]
	public void Decode_EveryColorTypeAndDepthWithEveryFilter_ReturnsTheExpectedPixels(int colorType, int depth, bool interlaced)
	{
		const int Width = 13;
		const int Height = 11;

		int channels = PngTestHelpers.Channels(colorType);

		var random = new Random((colorType * 100) + depth);

		int maxSample = (1 << depth) - 1;
		int[] samples = [.. Enumerable.Range(0, Width * Height * channels).Select(_ => random.Next(0, maxSample + 1))];

		byte[]? palette = null;

		if (colorType == 3)
		{
			byte[] colors = new byte[(1 << depth) * 3];
			random.NextBytes(colors);
			palette = colors;
		}

		for (int firstFilter = 0; firstFilter < 5; firstFilter++)
		{
			byte[] png = PngTestHelpers.Build(Width, Height, depth, colorType, interlaced, samples, palette, transparency: null, firstFilter);
			byte[] expected = PngTestHelpers.Expected(Width, Height, depth, colorType, samples, palette);

			RasterImage image = PngCodec.Decode(png).GetImage();

			Assert.AreSequenceEqual(
				expected,
				image.Pixels.ToArray(),
				$"type {colorType}, depth {depth}, interlaced {interlaced}, first filter {firstFilter}"
			);
		}
	}

	[TestMethod]
	public void Decode_AGrayImageWithATransparentColor_MakesThosePixelsTransparent()
	{
		int[] samples = [0, 1, 2, 3, 1, 1];
		byte[] transparency = PngTestHelpers.TransparentColor(1);

		byte[] png = PngTestHelpers.Build(width: 6, height: 1, depth: 2, colorType: 0, interlaced: false, samples, transparency: transparency);
		byte[] expected = PngTestHelpers.Expected(width: 6, height: 1, depth: 2, colorType: 0, samples, transparency: transparency);

		Assert.AreSequenceEqual(expected, PngCodec.Decode(png).GetImage().Pixels.ToArray());
		Assert.AreEqual(0, expected[7]);
		Assert.AreEqual(255, expected[3]);
	}

	[TestMethod]
	public void Decode_AnRgbImageWithATransparentColor_MakesThosePixelsTransparent()
	{
		int[] samples = [10, 20, 30, 10, 20, 31, 10, 20, 30];
		byte[] transparency = PngTestHelpers.TransparentColor(10, 20, 30);

		byte[] png = PngTestHelpers.Build(width: 3, height: 1, depth: 8, colorType: 2, interlaced: false, samples, transparency: transparency);
		byte[] pixels = PngCodec.Decode(png).GetImage().Pixels.ToArray();

		Assert.AreEqual(0, pixels[3]);
		Assert.AreEqual(255, pixels[7]);
		Assert.AreEqual(0, pixels[11]);
	}

	[TestMethod]
	public void Decode_APaletteImageWithAShortTransparencyChunk_LeavesTheOtherEntriesOpaque()
	{
		byte[] palette = [1, 2, 3, 4, 5, 6, 7, 8, 9];
		byte[] transparency = [10];

		byte[] png = PngTestHelpers.Build(width: 3, height: 1, depth: 8, colorType: 3, interlaced: false, samples: [0, 1, 2], palette, transparency);

		Assert.AreSequenceEqual(Rgba(1, 2, 3, 10, 4, 5, 6, 255, 7, 8, 9, 255), PngCodec.Decode(png).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_ACorruptedChunk_ThrowsInvalidData()
	{
		byte[] png = PngCodec.Encode(new RasterImage(2, 2, new byte[16]));
		png[^20] ^= 0x55;

		Assert.ThrowsExactly<InvalidDataException>(() => PngCodec.Decode(png).GetImage());
	}

	[TestMethod]
	[DataRow(0x80000000u, 1u)]
	[DataRow(0xFFFFFFFFu, 1u)]
	[DataRow(1u, 0x80000000u)]
	[DataRow(1u, 0xFFFFFFFFu)]
	[DataRow(0u, 1u)]
	[DataRow(1u, 0u)]
	public void Decode_AHeaderWhoseSizeIsOutsideTheSupportedRange_ThrowsInvalidData(uint width, uint height) =>
		Assert.ThrowsExactly<InvalidDataException>(() => PngCodec.Decode(PngTestHelpers.HeaderOnly(width, height)).GetImage());

	[TestMethod]
	public void Decode_ADecompressionBomb_IsRefusedFromTheHeaderBeforeAnythingIsAllocated()
	{
		byte[] bomb = PngTestHelpers.DecompressionBomb();

		long before = GC.GetAllocatedBytesForCurrentThread();

		ImageDecodeResult result = PngCodec.Decode(bomb);

		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, result.Outcome);
		Assert.AreEqual(8192, result.Width);
		Assert.AreEqual(8192, result.Height);

		Assert.IsLessThan(1_000_000, bomb.Length);
		Assert.IsLessThan(1L << 20, allocated, $"The refusal allocated {allocated:N0} bytes.");
	}

	[TestMethod]
	public void Decode_AnImageWithinMaxPixels_HoldsLittleBesidesItsPixels()
	{
		byte[] png = PngTestHelpers.ZeroImage(width: 2048, height: 2048, depth: 16, colorType: 6);

		long before = GC.GetAllocatedBytesForCurrentThread();

		RasterImage image = PngCodec.Decode(png, new ImageDecodeOptions { MaxPixels = 2048 * 2048 }).GetImage();

		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.AreEqual(2048, image.Width);

		Assert.IsLessThan(
			(2048L * 2048 * 4) + (4L << 20),
			allocated,
			$"The decoder allocated {allocated:N0} bytes for {2048L * 2048 * 4:N0} bytes of pixels."
		);
	}

	[TestMethod]
	public void Decode_AnImageOfExactlyMaxPixels_IsReadAndOneMorePixelIsRefused()
	{
		byte[] png = PngTestHelpers.ZeroImage(10, 10);

		Assert.AreEqual(10, PngCodec.Decode(png, new ImageDecodeOptions { MaxPixels = 100 }).GetImage().Width);
		Assert.AreEqual(ImageDecodeOutcome.TooLarge, PngCodec.Decode(png, new ImageDecodeOptions { MaxPixels = 99 }).Outcome);
	}

	[TestMethod]
	public void Decode_AnImageAboveTheDefaultMaxPixelsButWithinTheGivenOnes_IsRead()
	{
		byte[] png = PngTestHelpers.ZeroImage(width: 4097, height: 4097, depth: 1, colorType: 0);

		ImageDecodeResult refused = PngCodec.Decode(png);

		Assert.AreEqual(ImageDecodeOutcome.TooLarge, refused.Outcome);
		Assert.AreEqual(4097, refused.Width);
		Assert.AreEqual(4097, PngCodec.Decode(png, new ImageDecodeOptions { MaxPixels = 4097 * 4097 }).GetImage().Height);
	}

	[TestMethod]
	public void Decode_AMaxPixelsBelowOne_ThrowsArgumentOutOfRange() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PngCodec.Decode(PngCodec.Encode(new RasterImage(1, 1, new byte[4])), new ImageDecodeOptions { MaxPixels = 0 }).GetImage());

	[TestMethod]
	public void Decode_AFileCutByOneByte_IsIncompleteWithTheWholeImage()
	{
		RasterImage original = Noise(8, 8, opaque: false);
		byte[] png = PngCodec.Encode(original);

		RasterImage image = PngCodec.Instance.DecodeIncomplete(png[..^1]);

		Assert.AreSequenceEqual(original.Pixels.ToArray(), image.Pixels.ToArray());
		Assert.AreEqual("The PNG file ends before its IEND chunk.", PngCodec.Decode(png[..^1]).Message);
	}

	[TestMethod]
	[DataRow(false, DisplayName = "with alpha")]
	[DataRow(true, DisplayName = "opaque")]
	public void Decode_AFileCutInsideItsImageData_KeepsTheRowsBeforeTheCutAndLeavesTheRestBlack(bool opaque)
	{
		// Noise barely compresses, so a cut halfway through the image data falls about halfway down the image.
		RasterImage original = Noise(16, 16, opaque);
		byte[] png = PngCodec.Encode(original);
		int imageData = png.AsSpan().IndexOf("IDAT"u8) + 4;
		int imageDataLength = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(imageData - 8));

		byte[] cut = png[..(imageData + (imageDataLength / 2))];
		RasterImage image = PngCodec.Instance.DecodeIncomplete(cut);

		int rowBytes = 16 * 4;
		int kept = 0;

		while (image.Pixels.Span.Slice(kept * rowBytes, rowBytes).SequenceEqual(original.Pixels.Span.Slice(kept * rowBytes, rowBytes)))
			kept++;

		Assert.IsGreaterThan(2, kept);
		Assert.IsLessThan(14, kept);

		byte[] empty = [0, 0, 0, opaque ? (byte)255 : (byte)0];

		for (int i = kept * rowBytes; i < image.Pixels.Length; i += 4)
			Assert.AreSequenceEqual(empty, image.Pixels.Slice(i, 4).ToArray(), $"pixel {i / 4}");

		Assert.AreEqual("A PNG chunk is longer than the file.", PngCodec.Decode(cut).Message);
	}

	[TestMethod]
	public void Decode_AWholeFileWhoseImageDataEndsEarly_IsIncomplete()
	{
		RasterImage original = Noise(8, 8, opaque: true);
		byte[] png = PngCodec.Encode(original);
		int imageData = png.AsSpan().IndexOf("IDAT"u8) + 4;
		int imageDataLength = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(imageData - 8));

		using var shortened = new MemoryStream();

		shortened.Write(png.AsSpan(0, imageData - 8));
		PngTestHelpers.WriteChunk(shortened, "IDAT", png.AsSpan(imageData, imageDataLength / 2));
		PngTestHelpers.WriteChunk(shortened, "IEND", []);

		RasterImage image = PngCodec.Instance.DecodeIncomplete(shortened.ToArray());

		Assert.AreSequenceEqual(original.Pixels.Slice(0, 8 * 4).ToArray(), image.Pixels.Slice(0, 8 * 4).ToArray());
		Assert.AreEqual("The image data of the PNG file ends early.", PngCodec.Decode(shortened.ToArray()).Message);
	}

	[TestMethod]
	public void Decode_AFileCutBeforeItsImageData_ThrowsInvalidData()
	{
		byte[] png = PngCodec.Encode(Noise(8, 8, opaque: true));
		byte[] cut = png[..(png.AsSpan().IndexOf("IDAT"u8) + 4)];

		InvalidDataException thrown = Assert.ThrowsExactly<InvalidDataException>(() => PngCodec.Decode(cut));

		Assert.AreEqual("The PNG file ends before its IEND chunk.", thrown.Message);
	}

	[TestMethod]
	public void Decode_AWholeFile_SucceedsWithNoMessage()
	{
		ImageDecodeResult result = PngCodec.Decode(PngCodec.Encode(Noise(8, 8, opaque: false)));

		Assert.AreEqual(ImageDecodeOutcome.Succeeded, result.Outcome);
		Assert.IsTrue(result.HasImage);
		Assert.IsNull(result.Message);
	}

	/// <summary>An image of random pixels, which deflate barely shrinks, with a fixed seed.</summary>
	private static RasterImage Noise(int width, int height, bool opaque)
	{
		byte[] pixels = new byte[width * height * 4];

		new Random(7).NextBytes(pixels);

		for (int i = 3; i < pixels.Length; i += 4)
			pixels[i] = opaque ? (byte)255 : (byte)Math.Max((int)pixels[i], 1);

		return new RasterImage(width, height, pixels);
	}

	[TestMethod]
	public void Decode_BytesThatAreNoPng_ReturnsUnrecognized() => Assert.AreEqual(ImageDecodeOutcome.Unrecognized, PngCodec.Decode(new byte[100]).Outcome);

	[TestMethod]
	public void Decode_AnUnknownCriticalChunk_ReturnsUnsupported()
	{
		byte[] png = PngCodec.Encode(new RasterImage(1, 1, new byte[4]));
		using var tampered = new MemoryStream();

		tampered.Write(png.AsSpan(0, 33));
		PngChunkOperations.WriteChunk(tampered, "ABCD", [1, 2, 3]);
		tampered.Write(png.AsSpan(33));

		ImageDecodeResult result = PngCodec.Decode(tampered.ToArray());

		Assert.AreEqual(ImageDecodeOutcome.Unsupported, result.Outcome);
		Assert.AreEqual(1, result.Width);
	}

	[TestMethod]
	public void Decode_AnUnknownAncillaryChunk_IsSkipped()
	{
		byte[] png = PngCodec.Encode(new RasterImage(1, 1, new byte[] { 9, 8, 7, 255 }));
		using var tampered = new MemoryStream();

		tampered.Write(png.AsSpan(0, 33));
		PngChunkOperations.WriteChunk(tampered, "abCD", [1, 2, 3]);
		tampered.Write(png.AsSpan(33));

		Assert.AreSequenceEqual(new byte[] { 9, 8, 7, 255 }, PngCodec.Decode(tampered.ToArray()).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Decode_AHeaderThatClaimsMoreDataThanTheFileCouldHold_ThrowsBeforeAllocating()
	{
		using var file = new MemoryStream();
		byte[] header = new byte[13];

		BinaryPrimitives.WriteUInt32BigEndian(header, 8000);
		BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), 8000);

		header[8] = 8;
		header[9] = 6;

		file.Write(PngChunkOperations.Signature);

		PngChunkOperations.WriteChunk(file, "IHDR", header);
		PngChunkOperations.WriteChunk(file, "IDAT", [0x78, 0x9C, 0x03, 0x00, 0x00, 0x00, 0x00, 0x01]);
		PngChunkOperations.WriteChunk(file, "IEND", []);

		Assert.ThrowsExactly<InvalidDataException>(() => PngCodec.Decode(file.ToArray(), new ImageDecodeOptions { MaxPixels = 8000 * 8000 }));
	}

	[TestMethod]
	[DataRow(0, 3)]
	[DataRow(2, 4)]
	[DataRow(3, 16)]
	[DataRow(6, 4)]
	public void Decode_AnImpossibleColorTypeAndDepth_ThrowsInvalidData(int colorType, int depth)
	{
		byte[] png = PngTestHelpers.Build(width: 2, height: 2, depth: 8, colorType: 6, interlaced: false, samples: new int[16]);

		png[24] = (byte)depth;
		png[25] = (byte)colorType;

		BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(29), PngChunkOperations.Checksum(png.AsSpan(12, 17)));

		Assert.ThrowsExactly<InvalidDataException>(() => PngCodec.Decode(png).GetImage());
	}

	[TestMethod]
	public void Checksum_TheIendChunk_MatchesTheKnownValue()
	{
		byte[] iend = "IEND"u8.ToArray();
		Assert.AreEqual(0xAE426082u, PngChunkOperations.Checksum(iend));
	}

	[TestMethod]
	public void Encode_ThenDecode_ReturnsTheSamePixels()
	{
		var random = new Random(7);
		byte[] pixels = new byte[31 * 17 * 4];
		random.NextBytes(pixels);

		var image = new RasterImage(31, 17, pixels);

		Assert.AreSequenceEqual(pixels, PngCodec.Decode(PngCodec.Encode(image)).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_AnOpaqueImage_WritesRgbAndRoundTrips()
	{
		byte[] pixels = new byte[10 * 10 * 4];
		new Random(3).NextBytes(pixels);

		for (int i = 3; i < pixels.Length; i += 4)
			pixels[i] = 255;

		byte[] png = PngCodec.Encode(new RasterImage(10, 10, pixels));

		Assert.AreEqual(2, png[25]);
		Assert.AreSequenceEqual(pixels, PngCodec.Decode(png).GetImage().Pixels.ToArray());
	}

	[TestMethod]
	public void Encode_AnImageWithTransparency_WritesRgba()
	{
		byte[] png = PngCodec.Encode(new RasterImage(1, 1, new byte[] { 1, 2, 3, 4 }));
		Assert.AreEqual(6, png[25]);
	}

	[TestMethod]
	public void Encode_AFlatImage_CompressesFarBelowItsRawSize()
	{
		byte[] pixels = new byte[256 * 256 * 4];
		Array.Fill(pixels, (byte)200);

		Assert.IsLessThan(2000, PngCodec.Encode(new RasterImage(256, 256, pixels)).Length);
	}

	[TestMethod]
	[TestCategory("Integration")]
	public void Decode_ThePngFilesInTheSystemFolders_ReturnsPixelsThatRoundTripThroughTheEncoder()
	{
		string[] roots =
		[
			Environment.GetFolderPath(Environment.SpecialFolder.Windows),
			Path.GetDirectoryName(Environment.ProcessPath) ?? string.Empty,
			Environment.GetEnvironmentVariable("DOTNET_ROOT") ?? string.Empty,
			@"C:\Program Files\dotnet",
			"/usr/share/icons",
			"/usr/share/pixmaps",
		];

		List<string> files = [];

		foreach (string root in roots.Where(Directory.Exists).Distinct())
		{
			try
			{
				files.AddRange(
					Directory
						.EnumerateFiles(root, "*.png", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
						.Take(60)
				);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				// A folder the account cannot list adds no file.
			}
		}

		if (files.Count == 0)
			Assert.Inconclusive("This machine holds no PNG file in a system folder.");

		int decoded = 0;

		foreach (string file in files.Where(file => new FileInfo(file).Length < 2_000_000))
		{
			byte[] bytes = File.ReadAllBytes(file);
			ImageDecodeResult result = PngCodec.Decode(bytes);

			if (result.Outcome is ImageDecodeOutcome.TooLarge)
				continue;

			RasterImage image = result.GetImage();

			RasterImage again = PngCodec.Decode(PngCodec.Encode(image)).GetImage();

			Assert.AreSequenceEqual(image.Pixels.ToArray(), again.Pixels.ToArray(), file);
			decoded++;
		}

		Assert.IsGreaterThan(0, decoded);
	}
}
