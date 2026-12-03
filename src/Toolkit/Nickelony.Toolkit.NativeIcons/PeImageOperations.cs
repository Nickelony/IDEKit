using System.Buffers.Binary;
using System.Reflection.PortableExecutable;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>The arithmetic and the field edits that the rewrites of a PE image share.</summary>
internal static class PeImageOperations
{
	internal const int SectionHeaderLength = 40;

	// The specification caps the file alignment at 64 KiB; the cap on the section alignment keeps every aligned address inside an int.
	internal const int MaxFileAlignment = 0x10000;
	internal const int MaxSectionAlignment = 0x10000000;

	// Below this section alignment a loader requires every section to lie at the file offset that equals its address.
	internal const int PageSize = 0x1000;
	internal const int ChecksumOffset = 64;

	private const int DebugEntryLength = 28;

	internal static bool IsAlignment(int alignment, int maxAlignment) => alignment >= 0 && alignment <= maxAlignment && (alignment & (alignment - 1)) == 0;

	/// <exception cref="InvalidDataException">The aligned value passes the 2 GiB that an image holds.</exception>
	internal static int Align(int value, int alignment)
	{
		if (alignment <= 1)
			return value;

		long aligned = ((long)value + alignment - 1) / alignment * alignment;

		return aligned > int.MaxValue
			? throw new InvalidDataException("The layout of the executable passes the 2 GiB that an image holds.")
			: (int)aligned;
	}

	/// <summary>Maps the file offset that a 32-bit field holds, and leaves a zero field, which states no offset, alone.</summary>
	internal static void MapField(Span<byte> field, Func<int, int> map)
	{
		uint value = BinaryPrimitives.ReadUInt32LittleEndian(field);

		if (value is not 0 and <= int.MaxValue)
			BinaryPrimitives.WriteUInt32LittleEndian(field, (uint)map((int)value));
	}

	/// <summary>
	/// Maps the file offset of the raw data of each entry of the debug directory, in the bytes of the rewritten image.
	/// </summary>
	/// <param name="result">The bytes of the rewritten image.</param>
	/// <param name="headers">The headers of the image before the rewrite, which say where the directory was.</param>
	/// <param name="debug">The debug directory entry of the image before the rewrite.</param>
	/// <param name="map">Maps a file offset of the old image to the one of the new image.</param>
	internal static void MapDebugEntries(byte[] result, PEHeaders headers, DirectoryEntry debug, Func<int, int> map)
	{
		if (debug.Size == 0 || !headers.TryGetDirectoryOffset(debug, out int oldOffset))
			return;

		int newOffset = map(oldOffset);

		for (int i = 0; i < debug.Size / DebugEntryLength; i++)
		{
			int entry = newOffset + (i * DebugEntryLength);

			if (entry < 0 || entry > result.Length - DebugEntryLength)
				return;

			MapField(result.AsSpan(entry + 24), map);
		}
	}

	/// <summary>Stores the checksum of the bytes in the optional header, when the field holds one.</summary>
	/// <param name="result">The bytes of the image.</param>
	/// <param name="optionalHeader">The offset of the optional header.</param>
	/// <param name="stored">The checksum field before the rewrite; zero says the file keeps none.</param>
	internal static void RefreshChecksum(byte[] result, int optionalHeader, uint stored)
	{
		if (stored == 0)
			return;

		int offset = optionalHeader + ChecksumOffset;

		BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(offset), 0);
		BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(offset), ComputeChecksum(result, offset));
	}

	private static uint ComputeChecksum(byte[] bytes, int checksumOffset)
	{
		ulong sum = 0;

		for (int i = 0; i + 1 < bytes.Length; i += 2)
		{
			if (i == checksumOffset || i == checksumOffset + 2)
				continue;

			sum += BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i));
		}

		if (bytes.Length % 2 != 0)
			sum += bytes[^1];

		while ((sum >> 16) != 0)
			sum = (sum & 0xFFFF) + (sum >> 16);

		return (uint)(sum + (ulong)bytes.Length);
	}
}
