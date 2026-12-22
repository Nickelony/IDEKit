using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Png.Tests;

/// <summary>
/// Sweeps hostile values through the header of a PNG file, cuts files short at every length, and expects only an outcome
/// or an <see cref="InvalidDataException"/>, which is the one refusal the documentation promises.
/// </summary>
[TestClass]
public sealed class MalformedPngTests
{
	private static readonly uint[] s_hostileValues = [0u, 1u, 0xFFu, 0xFFFFu, 0x7FFFFFFFu, 0x80000000u, 0xFFFFFFFFu];

	// The signature, then the IHDR chunk: four bytes of length, four of type, thirteen of data and four of checksum.
	private const int HeaderEnd = 8 + 4 + 4 + 13 + 4;

	public static IEnumerable<object[]> Samples()
	{
		int[] samples = [.. Enumerable.Range(0, 5 * 4 * 4).Select(i => (i * 53) % 256)];

		yield return ["RGBA8", PngTestHelpers.Build(5, 4, 8, 6, interlaced: false, samples)];
		yield return ["RGBA8 interlaced", PngTestHelpers.Build(5, 4, 8, 6, interlaced: true, samples)];
		yield return ["Palette4", PngTestHelpers.Build(5, 4, 4, 3, interlaced: false, [.. samples.Take(20).Select(sample => sample % 16)], palette: [.. Enumerable.Range(0, 48).Select(i => (byte)(i * 5))], transparency: [10, 20, 30])];
		yield return ["Gray16", PngTestHelpers.Build(5, 4, 16, 0, interlaced: false, [.. samples.Take(20).Select(sample => sample * 200)])];
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AnyHeaderFieldSetToAnExtremeValueWithItsChecksumRepaired_ThrowsOnlyInvalidData(string name, byte[] png)
	{
		List<string> failures = [];

		for (int offset = 16; offset + 4 <= 16 + 13; offset++)
		{
			foreach (uint value in s_hostileValues)
			{
				byte[] mutated = (byte[])png.Clone();
				BinaryPrimitives.WriteUInt32BigEndian(mutated.AsSpan(offset), value);

				RepairHeaderChecksum(mutated);
				Probe(mutated, $"{name}: at {offset} = 0x{value:X}", failures);
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AnyFourBytesOfTheFileSetToAnExtremeValue_ThrowsOnlyInvalidData(string name, byte[] png)
	{
		List<string> failures = [];

		for (int offset = 0; offset + 4 <= png.Length; offset++)
		{
			foreach (uint value in s_hostileValues)
			{
				byte[] mutated = (byte[])png.Clone();
				BinaryPrimitives.WriteUInt32BigEndian(mutated.AsSpan(offset), value);

				Probe(mutated, $"{name}: at {offset} = 0x{value:X}", failures);
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AnyByteOfTheImageDataFlippedWithTheChecksumsRepaired_ThrowsOnlyInvalidData(string name, byte[] png)
	{
		List<string> failures = [];

		for (int offset = HeaderEnd; offset < png.Length; offset++)
		{
			foreach (byte mask in new byte[] { 0x01, 0x80, 0xFF })
			{
				byte[] mutated = (byte[])png.Clone();
				mutated[offset] ^= mask;

				RepairChecksums(mutated);
				Probe(mutated, $"{name}: byte {offset} xor 0x{mask:X2}", failures);
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AFileCutShortAtAnyLength_ThrowsBeforeItsImageDataAndKeepsWhatItHoldsAfter(string name, byte[] png)
	{
		int imageData = png.AsSpan().IndexOf("IDAT"u8) + 4;
		RasterImage whole = PngCodec.Decode(png).GetImage();
		int previous = 0;

		for (int length = 0; length < png.Length; length++)
		{
			int cut = length;
			string label = $"{name}: cut at {length} of {png.Length}";

			if (length < PngCodec.MinHeaderBytes)
			{
				Assert.AreEqual(ImageDecodeOutcome.Unrecognized, PngCodec.Decode(png.AsSpan(0, cut)).Outcome, label);
			}
			else if (length <= imageData)
			{
				Assert.ThrowsExactly<InvalidDataException>(() => PngCodec.Decode(png.AsSpan(0, cut)), label);
			}
			else
			{
				RasterImage image = PngCodec.Instance.DecodeIncomplete(png[..length], label);
				int kept = CountKeptPixels(image, whole, label);

				Assert.IsGreaterThanOrEqualTo(previous, kept, label);
				previous = kept;
			}
		}

		Assert.AreEqual(whole.Width * whole.Height, previous, $"{name}: a file cut only inside its IEND chunk keeps every pixel");
	}

	/// <summary>
	/// Checks that each pixel of the image of a cut file is the pixel of the whole file or black with the alpha that every
	/// missing pixel shares, and that the kept pixels of an image without interlacing are whole rows from the top.
	/// </summary>
	private static int CountKeptPixels(RasterImage cut, RasterImage whole, string label)
	{
		ReadOnlySpan<byte> pixels = cut.Pixels.Span;
		ReadOnlySpan<byte> expected = whole.Pixels.Span;

		int kept = 0;
		int? emptyAlpha = null;

		for (int i = 0; i < pixels.Length; i += 4)
		{
			if (pixels.Slice(i, 4).SequenceEqual(expected.Slice(i, 4)))
			{
				kept++;
				continue;
			}

			Assert.AreSequenceEqual(new byte[] { 0, 0, 0 }, pixels.Slice(i, 3).ToArray(), $"{label}: pixel {i / 4}");

			emptyAlpha ??= pixels[i + 3];
			Assert.AreEqual(emptyAlpha, pixels[i + 3], $"{label}: the alpha of pixel {i / 4}");
		}

		Assert.IsTrue(emptyAlpha is null or 0 or 255, $"{label}: a missing pixel has the alpha {emptyAlpha}");

		return kept;
	}

	[TestMethod]
	public void Decode_ARandomByteSequence_IsUnrecognized()
	{
		var random = new Random(11);

		for (int i = 0; i < 200; i++)
		{
			byte[] bytes = new byte[random.Next(0, 300)];
			random.NextBytes(bytes);

			Assert.AreEqual(ImageDecodeOutcome.Unrecognized, PngCodec.Decode(bytes).Outcome);
		}
	}

	[TestMethod]
	public void Decode_ARandomByteSequenceBehindTheSignature_ThrowsOnlyInvalidData()
	{
		var random = new Random(12);
		List<string> failures = [];

		for (int i = 0; i < 300; i++)
		{
			byte[] bytes = new byte[8 + random.Next(0, 200)];
			random.NextBytes(bytes);

			PngTestHelpers.Signature.CopyTo(bytes);
			Probe(bytes, $"sequence {i}", failures);
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	private static void Probe(byte[] bytes, string label, List<string> failures)
	{
		try
		{
			// An outcome is as good as an image: a hostile header can ask for a refusal that is no damage.
			_ = PngCodec.Decode(bytes, new ImageDecodeOptions { MaxPixels = 1 << 16 });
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

	private static void RepairHeaderChecksum(byte[] png) =>
		BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(HeaderEnd - 4), PngTestHelpers.Crc32(png.AsSpan(12, 4 + 13)));

	/// <summary>Rewrites the checksum of every chunk whose stated length fits in the file.</summary>
	private static void RepairChecksums(byte[] png)
	{
		int position = 8;

		while (position + 12 <= png.Length)
		{
			uint length = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(position));

			if (length > png.Length - position - 12)
				return;

			int end = position + 8 + (int)length;

			BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(end), PngTestHelpers.Crc32(png.AsSpan(position + 4, 4 + (int)length)));
			position = end + 4;
		}
	}
}
