using System.Buffers.Binary;
using System.Reflection.PortableExecutable;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>A PE image held in memory, whose resource section can be read and rewritten.</summary>
/// <remarks>
/// <para>
/// A rewrite keeps the virtual address of every section that holds code or data, so nothing that refers
/// to an address is touched. It chooses the first of these places for the new resource section that its image allows:
/// </para>
/// <list type="number">
/// <item>
/// <description>
/// In place, when the section is the last one or the new section still fits before the next one. The file offsets
/// of what follows the old section move up.
/// </description>
/// </item>
/// <item>
/// <description>
/// Behind the last section, when the section table has a free slot. The old range stays as an empty section,
/// because the loader maps sections without a gap, and the file offsets of what follows the old section move up.
/// </description>
/// </item>
/// <item>
/// <description>
/// Behind the last section after <see cref="PeHeaderExpander"/> made the slot, when the headers of the image are full
/// and have room to grow. Every file offset of the image moves back with the data of the sections.
/// </description>
/// </item>
/// <item>
/// <description>
/// In place with the sections behind it moved up, when only the base relocation section follows and the image
/// cannot grow its headers. The base relocation directory, the size of the image and the file offsets follow it.
/// </description>
/// </item>
/// </list>
/// <para>
/// Every file offset that points behind the old section is mapped to its new place: the section table, the
/// pointer to the COFF symbol table and the debug directory entries. An image with a certificate table is no
/// input of a rewrite, because its digest covers what changes: the caller removes the signature first.
/// </para>
/// </remarks>
internal sealed class PeImage
{
	private const int ResourceDirectoryIndex = 2;
	private const int SecurityDirectoryIndex = 4;
	private const int BaseRelocationDirectoryIndex = 5;
	private const int DebugDirectoryIndex = 6;
	private const int DebugEntryLength = 28;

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

	/// <summary>Whether the image carries a certificate table, which a rewrite invalidates.</summary>
	internal bool IsSigned => _peHeader.CertificateTableDirectory.Size != 0;

	private int OptionalHeader => _headers.PEHeaderStartOffset;

	private int DirectoryTable => OptionalHeader + (_peHeader.Magic == PEMagic.PE32Plus ? 112 : 96);

	private int SectionTable => OptionalHeader + _headers.CoffHeader.SizeOfOptionalHeader;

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
			(long)headers.PEHeaderStartOffset
				+ headers.CoffHeader.SizeOfOptionalHeader
				+ ((long)headers.SectionHeaders.Length * PeImageOperations.SectionHeaderLength)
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

	/// <summary>Writes the image without its certificate table.</summary>
	/// <returns>
	/// The bytes of the image with an empty security directory; the certificate is cut off when it ends the file,
	/// and the checksum is recomputed when the image had one.
	/// </returns>
	internal byte[] WithoutSignature()
	{
		DirectoryEntry certificate = _peHeader.CertificateTableDirectory;

		// The address field of the security directory is a file offset and not an address.
		long start = certificate.RelativeVirtualAddress;
		long end = start + certificate.Size;
		long sectionsEnd = 0;

		foreach (SectionHeader section in _headers.SectionHeaders)
		{
			if (section.SizeOfRawData > 0)
				sectionsEnd = Math.Max(sectionsEnd, (long)section.PointerToRawData + section.SizeOfRawData);
		}

		int length = start >= sectionsEnd && start <= _bytes.Length && end >= _bytes.Length ? (int)start : _bytes.Length;
		byte[] result = _bytes.AsSpan(0, length).ToArray();

		int entry = DirectoryTable + (SecurityDirectoryIndex * 8);

		if (ReadDirectoryCount() > SecurityDirectoryIndex && entry + 8 <= Math.Min(SectionTable, result.Length))
			result.AsSpan(entry, 8).Clear();

		PeImageOperations.RefreshChecksum(result, OptionalHeader, _peHeader.CheckSum);

		return result;
	}

	/// <summary>Writes the image with another resource tree.</summary>
	/// <param name="resources">The tree that takes the place of the resource section.</param>
	/// <returns>
	/// The bytes of the new image; the checksum is recomputed when the image had one. The image must carry
	/// no certificate table, since the rewrite moves what the digest covers.
	/// </returns>
	/// <exception cref="NotSupportedException">
	/// The image has no resource section, its resource directory is not the whole section, or no placement of the
	/// new section applies; the message names the constraint of each placement.
	/// </exception>
	internal byte[] WithResources(ResourceDirectory resources) => WithResources(resources, canGrowHeaders: true);

	private byte[] WithResources(ResourceDirectory resources, bool canGrowHeaders)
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

		if (
			!PeImageOperations.IsAlignment(peHeader.FileAlignment, PeImageOperations.MaxFileAlignment)
			|| !PeImageOperations.IsAlignment(peHeader.SectionAlignment, PeImageOperations.MaxSectionAlignment)
		)
		{
			throw new InvalidDataException("The headers of the executable state an alignment that is no power of two within the range of a loader.");
		}

		ImagePlacement extents = Measure(section, oldEnd: oldStart + section.SizeOfRawData);
		byte[] tree = resources.Serialize((uint)section.VirtualAddress);

		bool isLast = extents.NextAddress == int.MaxValue;
		bool fits = isLast || section.VirtualAddress + (long)PeImageOperations.Align(tree.Length, peHeader.SectionAlignment) <= extents.NextAddress;

		if (fits)
			return WriteInPlace(section, extents, tree, followerShift: 0, isLast);

		string? noSlot = FindSlotProblem();

		if (noSlot is null)
			return WriteBehindLast(section, extents, resources);

		string? noGrowth = null;

		if (canGrowHeaders)
		{
			if (PeHeaderExpander.TryGrow(_bytes, _headers, peHeader, out byte[]? grown, out noGrowth))
				return Open(grown).WithResources(resources, canGrowHeaders: false);
		}

		if (TryPlanFollowerShift(section, extents, tree.Length, out int shift, out string? noMove))
			return WriteInPlace(section, extents, tree, shift, isLast: false);

		throw new UnrewritableExecutableException(
			$"The new resources do not fit before the next section, and no other placement applies. {noSlot} {noGrowth} {noMove}"
		);
	}

	private ImagePlacement Measure(SectionHeader section, int oldEnd)
	{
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

		if (imageEndSpan > int.MaxValue - PeImageOperations.MaxSectionAlignment)
			throw new InvalidDataException("The sections of the executable reach beyond the 2 GiB that an image holds.");

		// A section whose raw data is declared past the end of the file keeps the bytes the file has.
		return new ImagePlacement(
			OldStart: section.PointerToRawData,
			OldEnd: oldEnd,
			RawEnd: (int)Math.Min(rawEndSpan, _bytes.Length),
			ImageEnd: (int)imageEndSpan,
			NextAddress: nextAddress
		);
	}

	/// <summary>Finds why the section table cannot take another section header, or reports <see langword="null"/>.</summary>
	private string? FindSlotProblem()
	{
		int count = _headers.SectionHeaders.Length;
		int tableEnd = SectionTable + ((count + 1) * PeImageOperations.SectionHeaderLength);

		int firstData = _peHeader.SizeOfHeaders;

		foreach (SectionHeader other in _headers.SectionHeaders)
		{
			if (other.SizeOfRawData > 0)
				firstData = Math.Min(firstData, other.PointerToRawData);
		}

		if (tableEnd > firstData)
			return "The headers of the executable have no room for another section header.";

		// The area behind the section table can hold data of its own, such as the bound import table.
		if (tableEnd > _bytes.Length || _bytes.AsSpan(tableEnd - PeImageOperations.SectionHeaderLength, PeImageOperations.SectionHeaderLength).ContainsAnyExcept((byte)0))
			return "The area behind the section table holds data that a new section header would overwrite.";

		return null;
	}

	/// <summary>
	/// Plans to grow the resource section in place and move the sections behind it up, which only a section that the base
	/// relocation directory alone refers to can do.
	/// </summary>
	private bool TryPlanFollowerShift(SectionHeader resource, ImagePlacement extents, int treeLength, out int shift, out string? problem)
	{
		shift = 0;

		foreach (SectionHeader follower in _headers.SectionHeaders)
		{
			if (follower.VirtualAddress > resource.VirtualAddress && !IsOnlyRelocations(follower))
			{
				problem = $"The section {follower.Name} follows the resources, and something other than the base relocation table refers to it by address.";
				return false;
			}
		}

		long moved = (long)resource.VirtualAddress + PeImageOperations.Align(treeLength, _peHeader.SectionAlignment) - extents.NextAddress;

		if (moved + _peHeader.SizeOfImage > int.MaxValue - PeImageOperations.MaxSectionAlignment)
		{
			problem = "Moving the sections behind the resources would pass the 2 GiB that an image holds.";
			return false;
		}

		shift = (int)moved;
		problem = null;

		return true;
	}

	/// <summary>Whether the base relocation table is all that refers to the section, so that the table can follow a move.</summary>
	private bool IsOnlyRelocations(SectionHeader section)
	{
		DirectoryEntry relocations = _peHeader.BaseRelocationTableDirectory;

		if (relocations.Size == 0 || !Contains(section, relocations.RelativeVirtualAddress))
			return false;

		int directoryCount = ReadDirectoryCount();

		for (int index = 0; index < directoryCount; index++)
		{
			if (index is SecurityDirectoryIndex or BaseRelocationDirectoryIndex)
				continue;

			if (ReadDirectory(index) is { Size: > 0 } directory && Contains(section, directory.RelativeVirtualAddress))
				return false;
		}

		return !DebugDataIsIn(section);
	}

	private bool DebugDataIsIn(SectionHeader section)
	{
		DirectoryEntry debug = _peHeader.DebugTableDirectory;

		if (debug.Size == 0 || !_headers.TryGetDirectoryOffset(debug, out int offset))
			return false;

		for (int i = 0; i < debug.Size / DebugEntryLength; i++)
		{
			int entry = offset + (i * DebugEntryLength);

			if (entry < 0 || entry > _bytes.Length - DebugEntryLength)
				break;

			// The address of the raw data of an entry is a relative virtual address, and its file offset follows it.
			if (Contains(section, BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(entry + 20))))
				return true;
		}

		return false;
	}

	private static bool Contains(SectionHeader section, int address) =>
		address >= section.VirtualAddress && address < (long)section.VirtualAddress + Math.Max(section.VirtualSize, section.SizeOfRawData);

	private int ReadDirectoryCount()
	{
		int field = DirectoryTable - 4;

		return field < 0 || field + 4 > _bytes.Length ? 0 : (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(_bytes.AsSpan(field)), 16u);
	}

	private DirectoryEntry ReadDirectory(int index)
	{
		int offset = DirectoryTable + (index * 8);

		return offset < 0 || offset + 8 > Math.Min(SectionTable, _bytes.Length)
			? default
			: new DirectoryEntry(
				BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(offset)),
				BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(offset + 4))
			);
	}

	/// <summary>
	/// Writes the resource section at its address, and moves the sections behind it up by <paramref name="followerShift"/>
	/// addresses when the section outgrew the space in front of them.
	/// </summary>
	private byte[] WriteInPlace(SectionHeader section, ImagePlacement extents, byte[] tree, int followerShift, bool isLast)
	{
		int newRawSize = PeImageOperations.Align(tree.Length, _peHeader.FileAlignment);
		int delta = newRawSize - section.SizeOfRawData;

		byte[] result = new byte[_bytes.Length + delta];

		_bytes.AsSpan(0, extents.OldStart).CopyTo(result);
		tree.CopyTo(result, extents.OldStart);
		_bytes.AsSpan(extents.OldEnd).CopyTo(result.AsSpan(extents.OldStart + newRawSize));

		int resourceEnd = section.VirtualAddress + PeImageOperations.Align(tree.Length, _peHeader.SectionAlignment);

		// The loader needs the next section to start where the aligned size of this one ends, so a section that shrank keeps its range.
		int virtualSize = isLast || followerShift != 0 ? tree.Length : Math.Max(tree.Length, extents.NextAddress - section.VirtualAddress);

		PatchHeaders(
			result,
			old: section,

			placement: new ResourcePlacement(
				VirtualSize: virtualSize,
				DirectorySize: tree.Length,
				RawSize: newRawSize,
				Address: section.VirtualAddress,
				RawStart: extents.OldStart,
				ImageSize: followerShift > 0 ? _peHeader.SizeOfImage + followerShift : isLast ? resourceEnd : 0,
				followerShift
			),

			map: offset => offset >= extents.OldEnd ? offset + delta : offset
		);

		return result;
	}

	/// <summary>
	/// Writes the resource section behind the last section, and leaves its old address range as an empty section.
	/// </summary>
	private byte[] WriteBehindLast(SectionHeader section, ImagePlacement extents, ResourceDirectory resources)
	{
		int newAddress = PeImageOperations.Align(extents.ImageEnd, _peHeader.SectionAlignment);
		byte[] tree = resources.Serialize((uint)newAddress);

		int newRawSize = PeImageOperations.Align(tree.Length, _peHeader.FileAlignment);
		int oldRawSize = section.SizeOfRawData;
		int newStart = extents.OldStart + (extents.RawEnd - extents.OldEnd);

		byte[] result = new byte[_bytes.Length - oldRawSize + newRawSize];

		_bytes.AsSpan(0, extents.OldStart).CopyTo(result);
		_bytes.AsSpan(extents.OldEnd, extents.RawEnd - extents.OldEnd).CopyTo(result.AsSpan(extents.OldStart));

		tree.CopyTo(result, newStart);
		_bytes.AsSpan(extents.RawEnd).CopyTo(result.AsSpan(newStart + newRawSize));

		PatchHeaders(
			result,
			old: section,

			placement: new ResourcePlacement(
				VirtualSize: tree.Length,
				DirectorySize: tree.Length,
				RawSize: newRawSize,
				Address: newAddress,
				newStart,
				ImageSize: newAddress + PeImageOperations.Align(tree.Length, _peHeader.SectionAlignment),
				FollowerShift: 0
			),

			map: offset =>
				offset < extents.OldEnd ? offset
				: offset < extents.RawEnd ? offset - oldRawSize
				: offset - oldRawSize + newRawSize
		);

		return result;
	}

	private void PatchHeaders(byte[] result, SectionHeader old, ResourcePlacement placement, Func<int, int> map)
	{
		PEHeader peHeader = _peHeader;

		int optional = OptionalHeader;
		int directories = DirectoryTable;
		int sectionTable = SectionTable;
		int count = _headers.SectionHeaders.Length;

		// The rewritten image can end before a section table that a forged size of the optional header points at.
		if (directories > result.Length || sectionTable < directories || sectionTable + ((long)count * PeImageOperations.SectionHeaderLength) > result.Length)
			throw new InvalidDataException("The section table lies outside the file.");

		int directoryCount = BinaryPrimitives.ReadInt32LittleEndian(result.AsSpan(directories - 4));

		var entries = new List<byte[]>(count);

		for (int i = 0; i < count; i++)
		{
			byte[] entry = result.AsSpan(sectionTable + (i * PeImageOperations.SectionHeaderLength), PeImageOperations.SectionHeaderLength).ToArray();

			if (i != _resourceSection)
			{
				PeImageOperations.MapField(entry.AsSpan(20), map);
				PeImageOperations.MapField(entry.AsSpan(24), map);
				PeImageOperations.MapField(entry.AsSpan(28), map);

				if (placement.FollowerShift != 0 && _headers.SectionHeaders[i].VirtualAddress > old.VirtualAddress)
					BinaryPrimitives.WriteInt32LittleEndian(entry.AsSpan(12), _headers.SectionHeaders[i].VirtualAddress + placement.FollowerShift);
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
			entries[i].CopyTo(result, sectionTable + (i * PeImageOperations.SectionHeaderLength));

		if (moved)
		{
			Span<byte> uninitialized = result.AsSpan(optional + 12);

			BinaryPrimitives.WriteUInt32LittleEndian(
				uninitialized,
				BinaryPrimitives.ReadUInt32LittleEndian(uninitialized) + (uint)PeImageOperations.Align(old.VirtualSize, peHeader.SectionAlignment)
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

		if (placement.FollowerShift != 0)
			ShiftDirectories(result, directories, Math.Min(directoryCount, 16), old, placement.FollowerShift);

		Span<byte> resourceDirectory = result.AsSpan(directories + (ResourceDirectoryIndex * 8));

		BinaryPrimitives.WriteInt32LittleEndian(resourceDirectory, placement.Address);
		BinaryPrimitives.WriteInt32LittleEndian(resourceDirectory[4..], placement.DirectorySize);

		PeImageOperations.MapField(result.AsSpan(_headers.CoffHeaderStartOffset + 8), map);

		if (directoryCount > DebugDirectoryIndex)
			PeImageOperations.MapDebugEntries(result, _headers, peHeader.DebugTableDirectory, map);

		PeImageOperations.RefreshChecksum(result, optional, peHeader.CheckSum);
	}

	/// <summary>Moves the address of each directory that lies in a section that moved up with the shift of that section.</summary>
	private void ShiftDirectories(byte[] result, int directories, int count, SectionHeader resource, int shift)
	{
		for (int index = 0; index < count; index++)
		{
			int offset = directories + (index * 8);

			if (index == SecurityDirectoryIndex || offset + 8 > result.Length)
				continue;

			int address = BinaryPrimitives.ReadInt32LittleEndian(result.AsSpan(offset));

			if (address != 0 && _headers.SectionHeaders.Any(section => section.VirtualAddress > resource.VirtualAddress && Contains(section, address)))
				BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(offset), address + shift);
		}
	}

	/// <summary>The offsets and addresses that the section sizes of the old image give, which a placement needs.</summary>
	private readonly record struct ImagePlacement(int OldStart, int OldEnd, int RawEnd, int ImageEnd, int NextAddress);

	/// <summary>
	/// Where the rewritten resource section lies in the new image, the size of the resource directory in it, the new size
	/// of the image or 0 where it stays, and the number of addresses that the sections behind it moved up.
	/// </summary>
	private readonly record struct ResourcePlacement(
		int VirtualSize,
		int DirectorySize,
		int RawSize,
		int Address,
		int RawStart,
		int ImageSize,
		int FollowerShift
	);
}
