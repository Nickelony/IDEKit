using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Psd.Tests;

/// <summary>
/// Sweeps hostile values through a PSD file, cuts files short at every length, and expects an outcome or an
/// <see cref="InvalidDataException"/> and nothing else.
/// </summary>
[TestClass]
public sealed class MalformedPsdTests
{
	private static readonly uint[] s_hostileValues = [0u, 1u, 0xFFu, 0xFFFFu, 0x7FFFFFFFu, 0x80000000u, 0xFFFFFFFFu];

	private static double Sample(int channel, int x, int y) => ((x * 31) + (y * 17) + channel) % 256;

	public static IEnumerable<object[]> Samples()
	{
		byte[] resources = [.. PsdTestHelpers.Resource(1005, "ab", [1, 2, 3]), .. PsdTestHelpers.VersionInfo(hasRealMergedData: true)];

		yield return ["rgb raw", PsdTestHelpers.Build(5, 4, 4, 8, 3, Sample, resources: resources)];
		yield return ["rgb packbits", PsdTestHelpers.Build(5, 4, 3, 8, 3, (_, x, _) => x / 3, compression: 1, resources: resources)];
		yield return ["psb packbits", PsdTestHelpers.Build(5, 4, 3, 8, 3, (_, x, _) => x / 3, compression: 1, large: true, resources: resources)];
		yield return ["gray 16", PsdTestHelpers.Build(5, 4, 1, 16, 1, (_, x, y) => (x * 1000) + y, resources: resources)];
		yield return ["cmyk", PsdTestHelpers.Build(5, 4, 4, 8, 4, Sample, compression: 1, resources: resources)];
		yield return ["rgb 32", PsdTestHelpers.Build(3, 2, 3, 32, 3, (c, x, y) => (x + y + c) / 5.0, resources: resources)];
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AnyFourBytesOfTheFileSetToAnExtremeValue_ThrowsOnlyInvalidData(string name, byte[] psd)
	{
		List<string> failures = [];

		for (int offset = 0; offset + 4 <= psd.Length; offset++)
		{
			foreach (uint value in s_hostileValues)
			{
				byte[] mutated = (byte[])psd.Clone();
				BinaryPrimitives.WriteUInt32BigEndian(mutated.AsSpan(offset), value);

				Probe(mutated, $"{name}: at {offset} = 0x{value:X}", failures);
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AnyByteOfTheFileFlipped_ThrowsOnlyInvalidData(string name, byte[] psd)
	{
		List<string> failures = [];

		for (int offset = 0; offset < psd.Length; offset++)
		{
			foreach (byte mask in new byte[] { 0x01, 0x80, 0xFF })
			{
				byte[] mutated = (byte[])psd.Clone();
				mutated[offset] ^= mask;

				Probe(mutated, $"{name}: byte {offset} xor 0x{mask:X2}", failures);
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AFileCutShortAtAnyLength_ThrowsInvalidDataOnceTheSignatureIsThere(string name, byte[] psd)
	{
		for (int length = 0; length < psd.Length; length++)
		{
			int cut = length;

			if (length < PsdDecoder.MinHeaderLength)
				Assert.AreEqual(ImageDecodeOutcome.Unrecognized, PsdDecoder.Decode(psd.AsSpan(0, cut)).Outcome, $"{name}: cut at {length}");
			else
				Assert.ThrowsExactly<InvalidDataException>(() => PsdDecoder.Decode(psd.AsSpan(0, cut)), $"{name}: cut at {length} of {psd.Length}");
		}
	}

	[TestMethod]
	public void Decode_ARandomByteSequenceBehindTheSignature_ThrowsOnlyInvalidData()
	{
		var random = new Random(51);
		List<string> failures = [];

		for (int i = 0; i < 500; i++)
		{
			byte[] bytes = new byte[random.Next(26, 400)];
			random.NextBytes(bytes);

			"8BPS"u8.CopyTo(bytes);

			bytes[4] = 0;
			bytes[5] = (byte)random.Next(1, 3);
			bytes[12] = 0;
			bytes[13] = (byte)random.Next(1, 6);
			bytes[22] = 0;
			bytes[23] = (byte)new[] { 8, 16, 32 }[random.Next(3)];
			bytes[24] = 0;
			bytes[25] = (byte)new[] { 1, 3, 4 }[random.Next(3)];

			BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(14), (uint)random.Next(1, 20));
			BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(18), (uint)random.Next(1, 20));

			Probe(bytes, $"sequence {i}", failures);
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	private static void Probe(byte[] bytes, string label, List<string> failures)
	{
		try
		{
			// An outcome is as good as an image: a hostile header can ask for a refusal that is no damage.
			_ = PsdDecoder.Decode(bytes, new ImageDecodeOptions { MaxPixels = 1 << 16 });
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
