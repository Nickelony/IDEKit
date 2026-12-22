using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Tga.Tests;

/// <summary>
/// Sweeps hostile values through the header of a TGA file, cuts files short at every length, and expects an outcome or an
/// <see cref="InvalidDataException"/> and nothing else.
/// </summary>
[TestClass]
public sealed class MalformedTgaTests
{
	private static readonly uint[] s_hostileValues = [0u, 1u, 0xFFu, 0xFFFFu, 0x7FFFFFFFu, 0x80000000u, 0xFFFFFFFFu];

	public static IEnumerable<object[]> Samples()
	{
		yield return ["indexed 24-bit map", TgaTestHelpers.Build(TgaKind.All[0], top: false, right: false, runLength: false, footer: false)];
		yield return ["indexed 32-bit map, run-length", TgaTestHelpers.Build(TgaKind.All[1], top: true, right: true, runLength: true, footer: false)];
		yield return ["true color 16 bits", TgaTestHelpers.Build(TgaKind.All[5], top: false, right: false, runLength: false, footer: false)];
		yield return ["true color 24 bits, run-length", TgaTestHelpers.Build(TgaKind.All[6], top: true, right: false, runLength: true, footer: false)];
		yield return ["true color 32 bits with footer", TgaTestHelpers.Build(TgaKind.All[9], top: false, right: true, runLength: false, footer: true)];
		yield return ["gray 16 bits, run-length", TgaTestHelpers.Build(TgaKind.All[11], top: true, right: false, runLength: true, footer: false)];
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AnyFourBytesOfTheFileSetToAnExtremeValue_ThrowsOnlyInvalidData(string name, byte[] tga)
	{
		List<string> failures = [];

		for (int offset = 0; offset + 4 <= tga.Length; offset++)
		{
			foreach (uint value in s_hostileValues)
			{
				byte[] mutated = (byte[])tga.Clone();
				BinaryPrimitives.WriteUInt32LittleEndian(mutated.AsSpan(offset), value);

				Probe(mutated, $"{name}: at {offset} = 0x{value:X}", failures);
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AnyByteOfTheFileFlipped_ThrowsOnlyInvalidData(string name, byte[] tga)
	{
		List<string> failures = [];

		for (int offset = 0; offset < tga.Length; offset++)
		{
			foreach (byte mask in new byte[] { 0x01, 0x80, 0xFF })
			{
				byte[] mutated = (byte[])tga.Clone();
				mutated[offset] ^= mask;

				Probe(mutated, $"{name}: byte {offset} xor 0x{mask:X2}", failures);
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AFileCutShortBeforeTheEndOfItsPixels_ThrowsBeforeThePixelsAndKeepsTheirStartAfter(string name, byte[] tga)
	{
		bool footer = name.Contains("footer", StringComparison.Ordinal);
		int dataEnd = TgaTestHelpers.DataEnd(tga, footer);
		int pixelStart = TgaTestHelpers.PixelStart(tga);
		int bytesPerPixel = (tga[16] + 7) / 8;
		bool runLength = tga[2] >= 9;

		// A cut file has lost its footer, so the whole file it is checked against has none either.
		RasterImage whole = TgaCodec.Decode(tga.AsSpan(0, dataEnd)).GetImage();
		int previous = 0;

		for (int length = 0; length < dataEnd; length++)
		{
			int cut = length;
			string label = $"{name}: cut at {length} of {dataEnd}";

			if (length < TgaCodec.MinHeaderBytes)
			{
				Assert.AreEqual(ImageDecodeOutcome.Unrecognized, TgaCodec.Decode(tga.AsSpan(0, cut)).Outcome, label);
			}
			else if (length < pixelStart)
			{
				Assert.ThrowsExactly<InvalidDataException>(() => TgaCodec.Decode(tga.AsSpan(0, cut)), label);
			}
			else
			{
				RasterImage image = TgaCodec.Instance.DecodeIncomplete(tga[..length], label);
				int kept = TgaTestHelpers.CountKeptPixels(image, whole, tga, label);

				Assert.IsGreaterThanOrEqualTo(previous, kept, label);

				if (!runLength)
					Assert.AreEqual((length - pixelStart) / bytesPerPixel, kept, label);

				previous = kept;
			}
		}
	}

	[TestMethod]
	public void Decode_ARandomByteSequenceWithAPlausibleHeader_ThrowsOnlyInvalidData()
	{
		var random = new Random(31);
		List<string> failures = [];

		for (int i = 0; i < 500; i++)
		{
			byte[] bytes = new byte[random.Next(18, 400)];
			random.NextBytes(bytes);

			bytes[1] = 0;
			bytes[2] = (byte)new[] { 2, 3, 10, 11 }[random.Next(4)];
			bytes[16] = (byte)new[] { 8, 16, 24, 32 }[random.Next(4)];
			bytes[12] = (byte)random.Next(1, 20);
			bytes[13] = 0;
			bytes[14] = (byte)random.Next(1, 20);
			bytes[15] = 0;

			Probe(bytes, $"sequence {i}", failures);
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	private static void Probe(byte[] bytes, string label, List<string> failures)
	{
		try
		{
			// An outcome is as good as an image: a hostile header can ask for a refusal that is no damage.
			_ = TgaCodec.Decode(bytes, new ImageDecodeOptions { MaxPixels = 1 << 16 });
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
