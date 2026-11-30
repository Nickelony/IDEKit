using System.Buffers.Binary;

namespace Nickelony.Toolkit.Imaging.Png;

/// <summary>
/// The byte layout shared by the PNG decoder and the PNG writer: the signature, the chunk frame and its checksum.
/// </summary>
internal static class PngChunkOperations
{
	internal const int SignatureLength = 8;
	internal const int ChunkOverhead = 12;

	private static readonly uint[] s_crcTable = BuildCrcTable();

	internal static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

	/// <summary>Computes the checksum of a chunk, which covers its type and its data.</summary>
	internal static uint Checksum(ReadOnlySpan<byte> typeAndData)
	{
		uint crc = 0xFFFFFFFF;

		foreach (byte value in typeAndData)
			crc = s_crcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);

		return crc ^ 0xFFFFFFFF;
	}

	/// <summary>
	/// Picks the neighbor that the Paeth filter predicts from, which is the one nearest to <c>left + up - upLeft</c>.
	/// </summary>
	internal static int Paeth(int left, int up, int upLeft)
	{
		int estimate = left + up - upLeft;
		int distanceLeft = Math.Abs(estimate - left);
		int distanceUp = Math.Abs(estimate - up);
		int distanceUpLeft = Math.Abs(estimate - upLeft);

		if (distanceLeft <= distanceUp && distanceLeft <= distanceUpLeft)
			return left;

		return distanceUp <= distanceUpLeft ? up : upLeft;
	}

	/// <summary>Writes one chunk: the length, the type, the data and the checksum.</summary>
	internal static void WriteChunk(Stream output, string type, ReadOnlySpan<byte> data)
	{
		byte[] frame = new byte[4 + data.Length];

		for (int i = 0; i < 4; i++)
			frame[i] = (byte)type[i];

		data.CopyTo(frame.AsSpan(4));

		Span<byte> number = stackalloc byte[4];

		BinaryPrimitives.WriteUInt32BigEndian(number, (uint)data.Length);

		output.Write(number);
		output.Write(frame);

		BinaryPrimitives.WriteUInt32BigEndian(number, Checksum(frame));
		output.Write(number);
	}

	private static uint[] BuildCrcTable()
	{
		uint[] table = new uint[256];

		for (uint n = 0; n < table.Length; n++)
		{
			uint c = n;

			for (int k = 0; k < 8; k++)
				c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;

			table[n] = c;
		}

		return table;
	}
}
