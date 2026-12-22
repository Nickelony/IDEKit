using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Bmp.Tests;

/// <summary>
/// Sweeps hostile values through every field of the headers of a BMP file, cuts files short at every length, and
/// expects only an outcome or an <see cref="InvalidDataException"/>, which is the one refusal the documentation promises.
/// </summary>
[TestClass]
public sealed class MalformedBmpTests
{
	private static readonly uint[] s_hostileValues = [0u, 1u, 0xFFu, 0xFFFFu, 0x7FFFFFFFu, 0x80000000u, 0xFFFFFFFFu];

	public static IEnumerable<object[]> Samples()
	{
		yield return ["Palette8", BmpTestHelpers.BuildFile(5, 5, 8, (x, y) => (uint)((x + y) % 2), palette: [0x000000, 0xFFFFFF])];
		yield return ["Palette4", BmpTestHelpers.BuildFile(5, 5, 4, (x, y) => (uint)((x + y) % 2), palette: [0x000000, 0xFFFFFF])];
		yield return ["Palette1", BmpTestHelpers.BuildFile(9, 3, 1, (x, y) => (uint)((x + y) % 2), palette: [0x000000, 0xFFFFFF])];
		yield return ["Rgb24", BmpTestHelpers.BuildFile(5, 5, 24)];
		yield return ["Rgb16", BmpTestHelpers.BuildFile(5, 5, 16, (x, y) => (uint)((x * 800) + y), masks: [0xF800, 0x07E0, 0x001F])];
		yield return ["Argb32", BmpTestHelpers.BuildFile(5, 5, 32, (x, y) => 0x80000000u | BmpTestHelpers.ColorOf(x, y))];
		yield return ["V4", BmpTestHelpers.BuildFile(5, 5, 32, masks: [0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000], headerLength: 108)];
		yield return ["V5", BmpTestHelpers.BuildFile(5, 5, 32, masks: [0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000], headerLength: 124)];
		yield return ["Os2", BmpTestHelpers.BuildFile(5, 5, 24, headerLength: 12)];
		yield return ["Rle8", RleSample(8, 1, palette: [0x000000, 0xFF0000, 0x00FF00, 0x0000FF], rows: [3, 1, 3, 2, 0, 0, 0, 4, 0, 1, 2, 3, 2, 0, 0, 0, 0, 2, 2, 0, 0, 3, 1, 2, 3, 0, 1, 3, 0, 1])];
		yield return ["Rle4", RleSample(4, 2, palette: [0x000000, 0xFF0000, 0x00FF00, 0x0000FF], rows: [5, 0x12, 0, 5, 0x31, 0x23, 0x10, 0, 0, 0, 0, 2, 3, 0, 0, 1])];
	}

	private static byte[] RleSample(int depth, uint compression, uint[] palette, byte[] rows) =>
		BmpTestHelpers.BuildFile(width: 10, height: 3, depth, palette: palette, compression: compression, rawRows: rows);

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AnyFieldOfTheHeadersSetToAnExtremeValue_ThrowsOnlyInvalidData(string name, byte[] bmp)
	{
		int headerSpan = Math.Min(bmp.Length, 14 + 124 + 16);

		List<string> failures = Sweep(name, bmp, headerSpan);

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AnyFourBytesOfTheFileSetToAnExtremeValue_ThrowsOnlyInvalidData(string name, byte[] bmp)
	{
		List<string> failures = Sweep(name, bmp, bmp.Length);

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AnyByteOfTheFileFlipped_ThrowsOnlyInvalidData(string name, byte[] bmp)
	{
		List<string> failures = [];

		for (int offset = 0; offset < bmp.Length; offset++)
		{
			foreach (byte mask in new byte[] { 0x01, 0x80, 0xFF })
			{
				byte[] mutated = (byte[])bmp.Clone();
				mutated[offset] ^= mask;

				Probe(mutated, $"{name}: byte {offset} xor 0x{mask:X2}", failures);
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AFileCutShortAtAnyLength_ThrowsOnlyInvalidData(string name, byte[] bmp)
	{
		List<string> failures = [];

		for (int length = 0; length < bmp.Length; length++)
			Probe(bmp[..length], $"{name}: cut at {length} of {bmp.Length}", failures);

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void DecodeDib_AnyFourBytesOfTheBitmapSetToAnExtremeValue_ThrowsOnlyInvalidData(string name, byte[] bmp)
	{
		List<string> failures = [];
		byte[] dib = bmp[14..];

		for (int offset = 0; offset + 4 <= dib.Length; offset++)
		{
			foreach (uint value in s_hostileValues)
			{
				byte[] mutated = (byte[])dib.Clone();
				BinaryPrimitives.WriteUInt32LittleEndian(mutated.AsSpan(offset), value);

				try
				{
					_ = BmpCodec.DecodeDib(mutated, new ImageDecodeOptions { MaxPixels = 1 << 16 }, out _);
				}
				catch (InvalidDataException)
				{
					// The refusal the documentation promises.
				}
				catch (Exception exception)
				{
					failures.Add($"{name}: at {offset} = 0x{value:X}: {exception.GetType().Name}: {exception.Message}");
				}
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AFileOfAnUncompressedSampleCutShortAtAnyLength_ThrowsBeforeItsPixelsAndKeepsTheWholePixelsAfter(string name, byte[] bmp)
	{
		if (name.StartsWith("Rle", StringComparison.Ordinal))
			return;

		int dataOffset = BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(10));
		bool core = BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(14)) == 12;
		int width = core ? BinaryPrimitives.ReadUInt16LittleEndian(bmp.AsSpan(18)) : BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(18));
		int depth = BinaryPrimitives.ReadUInt16LittleEndian(bmp.AsSpan(core ? 24 : 28));
		int stride = ((width * depth) + 31) / 32 * 4;

		RasterImage whole = BmpCodec.Decode(bmp).GetImage();

		for (int length = 0; length < bmp.Length; length++)
		{
			int cut = length;
			string label = $"{name}: cut at {length} of {bmp.Length}";

			if (length < BmpCodec.MinHeaderBytes)
			{
				Assert.AreEqual(ImageDecodeOutcome.Unrecognized, BmpCodec.Decode(bmp.AsSpan(0, cut)).Outcome, label);
			}
			else if (length < dataOffset)
			{
				Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(bmp.AsSpan(0, cut)), label);
			}
			else
			{
				int available = length - dataOffset;
				int kept = (available / stride * width) + Math.Min(width, available % stride * 8 / depth);

				AssertKeptBottomUp(BmpCodec.Instance.DecodeIncomplete(bmp[..length], label), whole, kept, label);
			}
		}
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AFileOfARunLengthSampleCutShortAtAnyLength_ThrowsBeforeItsPixelsAndIsIncompleteInsideACommand(string name, byte[] bmp)
	{
		if (!name.StartsWith("Rle", StringComparison.Ordinal))
			return;

		int dataOffset = BinaryPrimitives.ReadInt32LittleEndian(bmp.AsSpan(10));

		for (int length = BmpCodec.MinHeaderBytes; length < bmp.Length; length++)
		{
			int cut = length;
			string label = $"{name}: cut at {length} of {bmp.Length}";

			if (length < dataOffset)
			{
				Assert.ThrowsExactly<InvalidDataException>(() => BmpCodec.Decode(bmp.AsSpan(0, cut)), label);
				continue;
			}

			// A cut between two commands leaves coded rows that are whole, and a cut inside one keeps what came before it.
			ImageDecodeResult result = BmpCodec.Decode(bmp.AsSpan(0, cut));

			if (result.Outcome == ImageDecodeOutcome.Incomplete)
				_ = BmpCodec.Instance.DecodeIncomplete(bmp[..length], label);
			else
				Assert.AreEqual(ImageDecodeOutcome.Succeeded, result.Outcome, label);
		}
	}

	/// <summary>Checks that the first pixels of a bottom-up bitmap, in the order of the file, are those of the whole file, and the rest are black.</summary>
	private static void AssertKeptBottomUp(RasterImage cut, RasterImage whole, int kept, string label)
	{
		int? emptyAlpha = null;

		for (int i = 0; i < cut.Width * cut.Height; i++)
		{
			int x = i % cut.Width;
			int y = cut.Height - 1 - (i / cut.Width);
			byte[] pixel = BmpTestHelpers.Pixel(cut, x, y);

			if (i < kept)
			{
				Assert.AreSequenceEqual(BmpTestHelpers.Pixel(whole, x, y), pixel, $"{label}: kept pixel {i}");
				continue;
			}

			Assert.AreSequenceEqual(new byte[] { 0, 0, 0 }, pixel[..3], $"{label}: missing pixel {i}");

			emptyAlpha ??= pixel[3];
			Assert.AreEqual(emptyAlpha, pixel[3], $"{label}: the alpha of missing pixel {i}");
		}

		Assert.IsTrue(emptyAlpha is null or 0 or 255, $"{label}: a missing pixel has the alpha {emptyAlpha}");
	}

	[TestMethod]
	public void Decode_ARandomByteSequenceBehindTheSignature_ThrowsOnlyInvalidData()
	{
		var random = new Random(21);
		List<string> failures = [];

		for (int i = 0; i < 500; i++)
		{
			byte[] bytes = new byte[random.Next(18, 300)];
			random.NextBytes(bytes);

			bytes[0] = (byte)'B';
			bytes[1] = (byte)'M';

			Probe(bytes, $"sequence {i}", failures);
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	private static List<string> Sweep(string name, byte[] bmp, int span)
	{
		List<string> failures = [];

		for (int offset = 0; offset + 4 <= span; offset++)
		{
			foreach (uint value in s_hostileValues)
			{
				byte[] mutated = (byte[])bmp.Clone();
				BinaryPrimitives.WriteUInt32LittleEndian(mutated.AsSpan(offset), value);

				Probe(mutated, $"{name}: at {offset} = 0x{value:X}", failures);
			}
		}

		return failures;
	}

	private static void Probe(byte[] bytes, string label, List<string> failures)
	{
		try
		{
			// An outcome is as good as an image: a hostile header can ask for a refusal that is no damage.
			_ = BmpCodec.Decode(bytes, new ImageDecodeOptions { MaxPixels = 1 << 16 });
		}
		catch (InvalidDataException)
		{
			// The refusal the documentation promises.
		}
		catch (Exception exception)
		{
			failures.Add($"{label}: {exception.GetType().Name}: {exception.Message} {exception.StackTrace?.Split('\n')[0]}");
		}
	}
}
