using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Pcx.Tests;

/// <summary>
/// Sweeps hostile values through a PCX file, cuts files short at every length, and expects an outcome or an
/// <see cref="InvalidDataException"/> and nothing else.
/// </summary>
[TestClass]
public sealed class MalformedPcxTests
{
	private static readonly uint[] s_hostileValues = [0u, 1u, 0xFFu, 0xFFFFu, 0x7FFFFFFFu, 0x80000000u, 0xFFFFFFFFu];

	public static IEnumerable<object[]> Samples()
	{
		yield return ["eight bits", PcxTestHelpers.BuildIndexed(5, 4, (x, y) => (x * 3) + y)];
		yield return ["eight bits with a flat row", PcxTestHelpers.BuildIndexed(70, 2, (x, y) => y == 0 ? 7 : x)];
		yield return ["twenty-four bits", PcxTestHelpers.BuildPlanar(5, 4, (x, y) => [(byte)(x * 9), (byte)(y * 9), 200])];
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AnyFourBytesOfTheFileSetToAnExtremeValue_ThrowsOnlyInvalidData(string name, byte[] pcx)
	{
		List<string> failures = [];

		for (int offset = 0; offset + 4 <= Math.Min(pcx.Length, 200); offset++)
		{
			foreach (uint value in s_hostileValues)
			{
				byte[] mutated = (byte[])pcx.Clone();
				BinaryPrimitives.WriteUInt32LittleEndian(mutated.AsSpan(offset), value);

				Probe(mutated, $"{name}: at {offset} = 0x{value:X}", failures);
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AnyByteOfTheFileFlipped_ThrowsOnlyInvalidData(string name, byte[] pcx)
	{
		List<string> failures = [];

		for (int offset = 0; offset < pcx.Length; offset++)
		{
			foreach (byte mask in new byte[] { 0x01, 0x80, 0xFF })
			{
				byte[] mutated = (byte[])pcx.Clone();
				mutated[offset] ^= mask;

				Probe(mutated, $"{name}: byte {offset} xor 0x{mask:X2}", failures);
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DynamicData(nameof(Samples))]
	public void Decode_AFileCutShortAtAnyLength_ThrowsUnlessA24BitFileKeepsItsWholeRows(string name, byte[] pcx)
	{
		bool planar = pcx[65] == 3;
		RasterImage whole = PcxCodec.Decode(pcx).GetImage();
		int previous = 0;

		for (int length = 0; length < pcx.Length; length++)
		{
			int cut = length;
			string label = $"{name}: cut at {length} of {pcx.Length}";

			if (length < PcxCodec.MinHeaderBytes)
			{
				Assert.AreEqual(ImageDecodeOutcome.Unrecognized, PcxCodec.Decode(pcx.AsSpan(0, cut)).Outcome, label);
			}
			else if (!planar || length < PcxTestHelpers.HeaderLength)
			{
				Assert.ThrowsExactly<InvalidDataException>(() => PcxCodec.Decode(pcx.AsSpan(0, cut)), label);
			}
			else
			{
				int kept = PcxTestHelpers.CountKeptRows(PcxCodec.Instance.DecodeIncomplete(pcx[..length], label), whole, label);

				Assert.IsGreaterThanOrEqualTo(previous, kept, label);
				Assert.IsLessThan(whole.Height, kept, label);

				previous = kept;
			}
		}
	}

	[TestMethod]
	public void Decode_ARandomByteSequenceWithAPlausibleHeader_ThrowsOnlyInvalidData()
	{
		var random = new Random(41);
		List<string> failures = [];

		for (int i = 0; i < 500; i++)
		{
			byte[] bytes = new byte[random.Next(128, 600)];
			random.NextBytes(bytes);

			bytes[0] = 0x0A;
			bytes[1] = 5;
			bytes[2] = 1;
			bytes[3] = 8;
			bytes[65] = (byte)new[] { 1, 3 }[random.Next(2)];

			BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), 0);
			BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6), 0);
			BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), (ushort)random.Next(0, 30));
			BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(10), (ushort)random.Next(0, 30));
			BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(66), (ushort)random.Next(0, 40));

			Probe(bytes, $"sequence {i}", failures);
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	private static void Probe(byte[] bytes, string label, List<string> failures)
	{
		try
		{
			// An outcome is as good as an image: a hostile header can ask for a refusal that is no damage.
			_ = PcxCodec.Decode(bytes, new ImageDecodeOptions { MaxPixels = 1 << 16 });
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
