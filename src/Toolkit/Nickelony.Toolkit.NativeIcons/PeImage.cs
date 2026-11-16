using System.Buffers.Binary;
using System.Reflection.PortableExecutable;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>A PE image held in memory, whose resource section can be read and rewritten.</summary>
/// <remarks>
/// <para>
/// A rewrite keeps the virtual address of every other section, so nothing that refers
/// to an address is touched. The new resource section stays in place when it is the last section or still fits
/// before the next one. Otherwise, it moves behind the last section, the old range stays as an empty section,
/// and the file offsets of what follows the old section move up.
/// </para>
/// <para>
/// Every file offset that points behind the old section is mapped to its new place: the section table,
/// the security directory, and the debug directory entries.
/// </para>
/// </remarks>
internal sealed class PeImage
{
	private const int SectionHeaderLength = 40;
	private const int DebugEntryLength = 28;
	private const int ResourceDirectoryIndex = 2;
	private const int SecurityDirectoryIndex = 4;
	private const int DebugDirectoryIndex = 6;
	private const int ChecksumOffset = 64;

	// The specification caps the file alignment at 64 KiB; the cap on the section alignment keeps every aligned address inside an int.
	private const int MaxFileAlignment = 0x10000;
	private const int MaxSectionAlignment = 0x10000000;

	private const uint GapSectionCharacteristics = 0x40000080;

	private static ReadOnlySpan<byte> GapSectionName => ".gap"u8;

	private readonly byte[] _bytes;
	private readonly PEHeaders _headers;
	private readonly PEHeader _peHeader;
	private readonly int _resourceSection;

	private PeImage(byte[] bytes, PEHeaders headers, PEHeader peHeader, int resourceSection)
	{
		_bytes = bytes;
		_headers = headers;
		_peHeader = peHeader;
		_resourceSection = resourceSection;
	}

	/// <summary>Opens the image.</summary>
	/// <exception cref="InvalidDataException">
	/// The bytes are no PE image, or the resource directory points outside the file.
	/// </exception>
	internal static PeImage Open(byte[] bytes)
	{
		PEHeaders headers;

		try
		{
			using var stream = new MemoryStream(bytes, writable: false);
			headers = new PEHeaders(stream);
		}
		catch (Exception exception) when (exception is BadImageFormatException or IOException)
		{
			throw new InvalidDataException("The file is no PE image.", exception);
		}

		if (headers.PEHeader is null)
			throw new InvalidDataException("The file is a COFF object and has no PE header.");

		PEHeader peHeader = headers.PEHeader;

		// The section table follows the optional header, whose size the file states, so a forged size can send the table past the end of the file.
		if (
			(long)headers.PEHeaderStartOffset + headers.CoffHeader.SizeOfOptionalHeader + ((long)headers.SectionHeaders.Length * SectionHeaderLength)
			> bytes.Length
		)
		{
			throw new InvalidDataException("The section table lies outside the file.");
		}

		DirectoryEntry resources = peHeader.ResourceTableDirectory;
		int section = resources.Size == 0 ? -1 : headers.GetContainingSectionIndex(resources.RelativeVirtualAddress);

		return new PeImage(bytes, headers, peHeader, resourceSection: section);
	}

	/// <summary>Reads the resource tree.</summary>
	/// <returns>The tree, which is empty when the image has no resources.</returns>
	internal ResourceDirectory ReadResources()
	{
		if (_resourceSection < 0)
			return new ResourceDirectory();

		SectionHeader section = _headers.SectionHeaders[_resourceSection];
		int start = section.PointerToRawData;

		if (start < 0 || start > _bytes.Length || section.SizeOfRawData < 0)
			throw new InvalidDataException("The resource section lies outside the file.");

		int length = Math.Min(section.SizeOfRawData, _bytes.Length - start);
		int treeOffset = _peHeader.ResourceTableDirectory.RelativeVirtualAddress - section.VirtualAddress;

		return ResourceDirectory.Parse(_bytes.AsSpan(start, length), (uint)section.VirtualAddress, treeOffset);
	}

	/// <summary>Writes the image with another resource tree.</summary>
	/// <param name="resources">The tree that takes the place of the resource section.</param>
	/// <returns>
	/// The bytes of the new image; the checksum is recomputed when the image had one, and a signature stops
	/// being valid.
	/// </returns>
	/// <exception cref="NotSupportedException">
	/// The image has no resource section, or its resource directory is not the whole section.
	/// </exception>
	internal byte[] WithResources(ResourceDirectory resources)
	{
		if (_resourceSection < 0)
			throw new NotSupportedException("The executable has no resource section to rewrite.");

		PEHeader peHeader = _peHeader;
		SectionHeader section = _headers.SectionHeaders[_resourceSection];

		if (peHeader.ResourceTableDirectory.RelativeVirtualAddress != section.VirtualAddress)
			throw new NotSupportedException("The resource directory does not start at the start of its section.");

		int oldStart = section.PointerToRawData;

		if (oldStart <= 0 || section.SizeOfRawData < 0 || oldStart > _bytes.Length - section.SizeOfRawData)
			throw new InvalidDataException("The resource section lies outside the file.");

		int oldEnd = oldStart + section.SizeOfRawData;

		if (!IsAlignment(peHeader.FileAlignment, MaxFileAlignment) || !IsAlignment(peHeader.SectionAlignment, MaxSectionAlignment))
			throw new InvalidDataException("The headers of the executable state an alignment that is no power of two within the range of a loader.");

		int nextAddress = int.MaxValue;

		long imageEndSpan = 0;
		long rawEndSpan = oldEnd;

		foreach (SectionHeader other in _headers.SectionHeaders)
		{
			imageEndSpan = Math.Max(imageEndSpan, (long)other.VirtualAddress + Math.Max(other.VirtualSize, other.SizeOfRawData));

			if (other.SizeOfRawData > 0)
				rawEndSpan = Math.Max(rawEndSpan, (long)other.PointerToRawData + other.SizeOfRawData);

			if (other.VirtualAddress > section.VirtualAddress)
				nextAddress = Math.Min(nextAddress, other.VirtualAddress);
		}

		if (imageEndSpan > int.MaxValue - MaxSectionAlignment)
			throw new InvalidDataException("The sections of the executable reach beyond the 2 GiB that an image holds.");

		// A section whose raw data is declared past the end of the file keeps the bytes the file has.
		int imageEnd = (int)imageEndSpan;
		int rawEnd = (int)Math.Min(rawEndSpan, _bytes.Length);

		bool isLast = nextAddress == int.MaxValue;
		byte[] tree = resources.Serialize((uint)section.VirtualAddress);
		bool fits = isLast || section.VirtualAddress + (long)Align(tree.Length, peHeader.SectionAlignment) <= nextAddress;
		int newAddress = section.VirtualAddress;

		if (!fits)
		{
			int tableEnd =
				_headers.PEHeaderStartOffset
				+ _headers.CoffHeader.SizeOfOptionalHeader
				+ ((_headers.SectionHeaders.Length + 1) * SectionHeaderLength);

			int firstData = peHeader.SizeOfHeaders;

			foreach (SectionHeader other in _headers.SectionHeaders)
			{
				if (other.SizeOfRawData > 0)
					firstData = Math.Min(firstData, other.PointerToRawData);
			}

			if (tableEnd > firstData)
				throw new NotSupportedException("The headers of the executable have no room for another section.");

			newAddress = Align(imageEnd, peHeader.SectionAlignment);
			tree = resources.Serialize((uint)newAddress);
		}

		int newRawSize = Align(tree.Length, peHeader.FileAlignment);
		int oldRawSize = section.SizeOfRawData;

		Func<int, int> map;
		byte[] result;

		if (fits)
		{
			int delta = newRawSize - oldRawSize;

			result = new byte[_bytes.Length + delta];
			_bytes.AsSpan(0, oldStart).CopyTo(result);
			tree.CopyTo(result, oldStart);
			_bytes.AsSpan(oldEnd).CopyTo(result.AsSpan(oldStart + newRawSize));
			map = offset => offset >= oldEnd ? offset + delta : offset;
		}
		else
		{
			int newStart = oldStart + (rawEnd - oldEnd);

			result = new byte[_bytes.Length - oldRawSize + newRawSize];

			_bytes.AsSpan(0, oldStart).CopyTo(result);
			_bytes.AsSpan(oldEnd, rawEnd - oldEnd).CopyTo(result.AsSpan(oldStart));

			tree.CopyTo(result, newStart);
			_bytes.AsSpan(rawEnd).CopyTo(result.AsSpan(newStart + newRawSize));

			map = offset =>
				offset < oldEnd ? offset
				: offset < rawEnd ? offset - oldRawSize
				: offset - oldRawSize + newRawSize;
		}

		int rawStart = fits ? oldStart : oldStart + (rawEnd - oldEnd);
		int resourceEnd = newAddress + Align(tree.Length, peHeader.SectionAlignment);

		PatchHeaders(
			result,
			old: section,

			placement: new ResourcePlacement(
				VirtualSize: tree.Length,
				RawSize: newRawSize,
				Address: newAddress,
				rawStart,
				ImageSize: isLast || !fits ? resourceEnd : 0
			),

			map
		);

		return result;
	}

	private void PatchHeaders(byte[] result, SectionHeader old, ResourcePlacement placement, Func<int, int> map)
	{
		PEHeader peHeader = _peHeader;
		bool isPlus = peHeader.Magic == PEMagic.PE32Plus;

		int optional = _headers.PEHeaderStartOffset;
		int directories = optional + (isPlus ? 112 : 96);
		int sectionTable = optional + _headers.CoffHeader.SizeOfOptionalHeader;
		int count = _headers.SectionHeaders.Length;

		// The rewritten image can end before a section table that a forged size of the optional header points at.
		if (directories > result.Length || sectionTable < directories || sectionTable + ((long)count * SectionHeaderLength) > result.Length)
			throw new InvalidDataException("The section table lies outside the file.");

		int directoryCount = BinaryPrimitives.ReadInt32LittleEndian(result.AsSpan(directories - 4));

		var entries = new List<byte[]>(count);

		for (int i = 0; i < count; i++)
		{
			byte[] entry = result.AsSpan(sectionTable + (i * SectionHeaderLength), SectionHeaderLength).ToArray();

			if (i != _resourceSection)
			{
				MapField(entry.AsSpan(20), map);
				MapField(entry.AsSpan(24), map);
				MapField(entry.AsSpan(28), map);
			}

			entries.Add(entry);
		}

		byte[] resource = entries[_resourceSection];
		bool moved = placement.Address != old.VirtualAddress;

		if (moved)
		{
			// The loader maps sections without a gap in the address space, so the old range stays as an empty section.
			byte[] gap = (byte[])resource.Clone();

			gap.AsSpan(0, 8).Clear();
			GapSectionName.CopyTo(gap);

			BinaryPrimitives.WriteInt32LittleEndian(gap.AsSpan(16), 0);
			BinaryPrimitives.WriteInt32LittleEndian(gap.AsSpan(20), 0);

			BinaryPrimitives.WriteUInt32LittleEndian(gap.AsSpan(36), GapSectionCharacteristics);
			entries[_resourceSection] = gap;
			entries.Add(resource);
			BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(_headers.CoffHeaderStartOffset + 2), (ushort)(count + 1));
		}

		BinaryPrimitives.WriteInt32LittleEndian(resource.AsSpan(8), placement.VirtualSize);
		BinaryPrimitives.WriteInt32LittleEndian(resource.AsSpan(12), placement.Address);
		BinaryPrimitives.WriteInt32LittleEndian(resource.AsSpan(16), placement.RawSize);
		BinaryPrimitives.WriteInt32LittleEndian(resource.AsSpan(20), placement.RawStart);

		for (int i = 0; i < entries.Count; i++)
			entries[i].CopyTo(result, sectionTable + (i * SectionHeaderLength));

		if (moved)
		{
			Span<byte> uninitialized = result.AsSpan(optional + 12);

			BinaryPrimitives.WriteUInt32LittleEndian(
				uninitialized,
				BinaryPrimitives.ReadUInt32LittleEndian(uninitialized) + (uint)Align(old.VirtualSize, peHeader.SectionAlignment)
			);
		}

		if (old.SectionCharacteristics.HasFlag(SectionCharacteristics.ContainsInitializedData))
		{
			Span<byte> initialized = result.AsSpan(optional + 8);
			long size = (long)BinaryPrimitives.ReadUInt32LittleEndian(initialized) + placement.RawSize - old.SizeOfRawData;

			BinaryPrimitives.WriteUInt32LittleEndian(initialized, (uint)Math.Max(0, size));
		}

		if (placement.ImageSize != 0)
			BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(optional + 56), placement.ImageSize);

		Span<byte> resourceDirectory = result.AsSpan(directories + (ResourceDirectoryIndex * 8));

		BinaryPrimitives.WriteInt32LittleEndian(resourceDirectory, placement.Address);
		BinaryPrimitives.WriteInt32LittleEndian(resourceDirectory[4..], placement.VirtualSize);

		if (directoryCount > SecurityDirectoryIndex)
			MapField(result.AsSpan(directories + (SecurityDirectoryIndex * 8)), map);

		if (directoryCount > DebugDirectoryIndex)
			MapDebugEntries(result, peHeader.DebugTableDirectory, map);

		if (peHeader.CheckSum != 0)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(optional + ChecksumOffset), 0);
			BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(optional + ChecksumOffset), ComputeChecksum(result, optional + ChecksumOffset));
		}
	}

	private void MapDebugEntries(byte[] result, DirectoryEntry debug, Func<int, int> map)
	{
		if (debug.Size == 0 || !_headers.TryGetDirectoryOffset(debug, out int oldOffset))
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

	private static void MapField(Span<byte> field, Func<int, int> map)
	{
		uint value = BinaryPrimitives.ReadUInt32LittleEndian(field);

		if (value is not 0 and <= int.MaxValue)
			BinaryPrimitives.WriteUInt32LittleEndian(field, (uint)map((int)value));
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

	private static bool IsAlignment(int alignment, int max) => alignment >= 0 && alignment <= max && (alignment & (alignment - 1)) == 0;

	private static int Align(int value, int alignment)
	{
		if (alignment <= 1)
			return value;

		long aligned = ((long)value + alignment - 1) / alignment * alignment;

		return aligned > int.MaxValue
			? throw new InvalidDataException("The layout of the executable passes the 2 GiB that an image holds.")
			: (int)aligned;
	}

	/// <summary>
	/// Where the rewritten resource section lies in the new image, and the new size of the image or 0 where it stays.
	/// </summary>
	private readonly record struct ResourcePlacement(int VirtualSize, int RawSize, int Address, int RawStart, int ImageSize);
}
