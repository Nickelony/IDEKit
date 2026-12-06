using System.Buffers.Binary;
using System.Reflection.PortableExecutable;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Writes a <see cref="PeImage"/> with another resource tree in the place for it that the layout of the image allows.</summary>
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
/// pointer to the COFF symbol table and the debug directory entries.
/// </para>
/// <para>
/// Data behind the sections that no header points at, such as the payload of an installer, is found by its own file offset,
/// so no placement moves it: an image that carries such data is written in place with the old raw size of the section, and
/// one whose new resources need more room is refused.
/// </para>
/// </remarks>
internal static class ResourceSectionWriter
{
	private const int ResourceDirectoryIndex = 2;
	private const int BaseRelocationDirectoryIndex = 5;
	private const int DebugDirectoryIndex = 6;
	private const int DebugEntryLength = 28;

	private const uint GapSectionCharacteristics = 0x40000080;

	private static ReadOnlySpan<byte> GapSectionName => ".gap"u8;

	/// <summary>Writes the image with another resource tree.</summary>
	/// <param name="image">The image, which must carry no certificate table, since the rewrite moves what the digest covers.</param>
	/// <param name="resources">The tree that takes the place of the resource section.</param>
	/// <returns>The bytes of the new image; the checksum is recomputed when the image had one.</returns>
	/// <exception cref="NotSupportedException">The image has no resource section.</exception>
	/// <exception cref="UnrewritableExecutableException">
	/// The resource directory does not start at the start of its section, or no placement of the new section applies;
	/// the message names the constraint of each placement.
	/// </exception>
	internal static byte[] Write(PeImage image, ResourceDirectory resources) => Write(image, resources, canGrowHeaders: true);

	private static byte[] Write(PeImage image, ResourceDirectory resources, bool canGrowHeaders)
	{
		if (image.ResourceSection < 0)
			throw new NotSupportedException("The executable has no resource section to rewrite.");

		PEHeader peHeader = image.PeHeader;
		SectionHeader section = image.Headers.SectionHeaders[image.ResourceSection];

		if (peHeader.ResourceTableDirectory.RelativeVirtualAddress != section.VirtualAddress)
			throw new UnrewritableExecutableException("The resource directory does not start at the start of its section.");

		int oldStart = section.PointerToRawData;

		if (oldStart <= 0 || section.SizeOfRawData < 0 || oldStart > image.Bytes.Length - section.SizeOfRawData)
			throw new InvalidDataException("The resource section lies outside the file.");

		if (
			!PeImageOperations.IsAlignment(peHeader.FileAlignment, PeImageOperations.MaxFileAlignment)
			|| !PeImageOperations.IsAlignment(peHeader.SectionAlignment, PeImageOperations.MaxSectionAlignment)
		)
		{
			throw new InvalidDataException("The headers of the executable state an alignment that is no power of two within the range of a loader.");
		}

		ImagePlacement extents = Measure(image, section, oldEnd: oldStart + section.SizeOfRawData);
		byte[] tree = resources.Serialize((uint)section.VirtualAddress);

		bool isLast = extents.NextAddress == int.MaxValue;
		bool fits = isLast || section.VirtualAddress + (long)PeImageOperations.Align(tree.Length, peHeader.SectionAlignment) <= extents.NextAddress;

		// Every placement that changes the raw size of the section moves what lies behind the sections, and data there that no header
		// points at, such as the payload of an installer or a single-file bundle, is found by its own file offset. So such data
		// allows only the placement in place that keeps the raw size.
		if (FindOverlay(image, extents.RawEnd) is { } overlay)
		{
			if (fits && PeImageOperations.Align(tree.Length, peHeader.FileAlignment) <= section.SizeOfRawData)
				return WriteInPlace(image, section, extents, tree, followerShift: 0, isLast, keepsRawSize: true);

			throw new UnrewritableExecutableException(
				$"The executable carries {overlay.Length} bytes of data behind its sections at file offset 0x{overlay.Start:X}, such as the payload of an installer or a single-file bundle, which is found by its offset. The new resources need more room in the file than the old ones, and every placement of them would move that data. Write the icon before the data is appended."
			);
		}

		if (fits)
			return WriteInPlace(image, section, extents, tree, followerShift: 0, isLast);

		string? noSlot = FindSlotProblem(image);

		if (noSlot is null)
			return WriteBehindLast(image, section, extents, resources);

		string? noGrowth = null;

		if (canGrowHeaders)
		{
			if (PeHeaderExpander.TryGrow(image.Bytes, image.Headers, peHeader, out byte[]? grown, out noGrowth))
				return Write(PeImage.Open(grown), resources, canGrowHeaders: false);
		}

		if (TryPlanFollowerShift(image, section, extents, tree.Length, out int shift, out string? noMove))
			return WriteInPlace(image, section, extents, tree, shift, isLast: false);

		throw new UnrewritableExecutableException(
			$"The new resources do not fit before the next section, and no other placement applies. {noSlot} {noGrowth} {noMove}"
		);
	}

	private static ImagePlacement Measure(PeImage image, SectionHeader section, int oldEnd)
	{
		int nextAddress = int.MaxValue;

		long imageEndSpan = 0;
		long rawEndSpan = oldEnd;

		foreach (SectionHeader other in image.Headers.SectionHeaders)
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
			RawEnd: (int)Math.Min(rawEndSpan, image.Bytes.Length),
			ImageEnd: (int)imageEndSpan,
			NextAddress: nextAddress
		);
	}

	/// <summary>
	/// Finds the data behind the sections that no header points at, as an installer or a single-file bundle appends it, or
	/// reports <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// The COFF symbol table with its string table and the raw data of the debug directory entries lie there too, but the
	/// rewrite maps their pointers, so they may move. Zero bytes are padding and may move as well.
	/// </remarks>
	private static (int Start, int Length)? FindOverlay(PeImage image, int rawEnd)
	{
		byte[] bytes = image.Bytes;

		if (rawEnd >= bytes.Length)
			return null;

		var known = new List<(long Start, long End)>();

		CoffHeader coff = image.Headers.CoffHeader;
		long symbols = coff.PointerToSymbolTable;

		if (symbols >= rawEnd && symbols < bytes.Length)
		{
			// The string table follows the symbols, and its first four bytes hold its length, those four bytes included.
			long end = symbols + ((long)coff.NumberOfSymbols * 18);

			if (end >= 0 && end + 4 <= bytes.Length)
				end += Math.Max(4u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan((int)end)));

			known.Add((symbols, end));
		}

		DirectoryEntry debug = image.PeHeader.DebugTableDirectory;

		if (debug.Size > 0 && image.Headers.TryGetDirectoryOffset(debug, out int directory))
		{
			for (int i = 0; i < debug.Size / DebugEntryLength; i++)
			{
				int entry = directory + (i * DebugEntryLength);

				if (entry < 0 || entry > bytes.Length - DebugEntryLength)
					break;

				uint size = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entry + 16));
				uint pointer = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(entry + 24));

				if (pointer >= rawEnd)
					known.Add((pointer, (long)pointer + size));
			}
		}

		known.Sort();

		long position = rawEnd;

		foreach ((long start, long end) in known)
		{
			if (start > position && bytes.AsSpan((int)position, (int)(Math.Min(start, bytes.Length) - position)).ContainsAnyExcept((byte)0))
				return (rawEnd, bytes.Length - rawEnd);

			position = Math.Max(position, Math.Min(end, bytes.Length));
		}

		return position < bytes.Length && bytes.AsSpan((int)position).ContainsAnyExcept((byte)0) ? (rawEnd, bytes.Length - rawEnd) : null;
	}

	/// <summary>Finds why the section table cannot take another section header, or reports <see langword="null"/>.</summary>
	private static string? FindSlotProblem(PeImage image)
	{
		int count = image.Headers.SectionHeaders.Length;
		int tableEnd = image.SectionTable + ((count + 1) * PeImageOperations.SectionHeaderLength);

		int firstData = image.PeHeader.SizeOfHeaders;

		foreach (SectionHeader other in image.Headers.SectionHeaders)
		{
			if (other.SizeOfRawData > 0)
				firstData = Math.Min(firstData, other.PointerToRawData);
		}

		if (tableEnd > firstData)
			return "The headers of the executable have no room for another section header.";

		// The area behind the section table can hold data of its own, such as the bound import table.
		if (
			tableEnd > image.Bytes.Length
			|| image.Bytes.AsSpan(tableEnd - PeImageOperations.SectionHeaderLength, PeImageOperations.SectionHeaderLength).ContainsAnyExcept((byte)0)
		)
		{
			return "The area behind the section table holds data that a new section header would overwrite.";
		}

		return null;
	}

	/// <summary>
	/// Plans to grow the resource section in place and move the sections behind it up, which only a section that the base
	/// relocation directory alone refers to can do.
	/// </summary>
	private static bool TryPlanFollowerShift(
		PeImage image,
		SectionHeader resource,
		ImagePlacement extents,
		int treeLength,
		out int shift,
		out string? problem
	)
	{
		shift = 0;

		foreach (SectionHeader follower in image.Headers.SectionHeaders)
		{
			if (follower.VirtualAddress > resource.VirtualAddress && !IsOnlyRelocations(image, follower))
			{
				problem = $"The section {follower.Name} follows the resources, and something other than the base relocation table refers to it by address.";
				return false;
			}
		}

		long moved = (long)resource.VirtualAddress + PeImageOperations.Align(treeLength, image.PeHeader.SectionAlignment) - extents.NextAddress;

		if (moved + image.PeHeader.SizeOfImage > int.MaxValue - PeImageOperations.MaxSectionAlignment)
		{
			problem = "Moving the sections behind the resources would pass the 2 GiB that an image holds.";
			return false;
		}

		shift = (int)moved;
		problem = null;

		return true;
	}

	/// <summary>Whether the base relocation table is all that refers to the section, so that the table can follow a move.</summary>
	private static bool IsOnlyRelocations(PeImage image, SectionHeader section)
	{
		DirectoryEntry relocations = image.PeHeader.BaseRelocationTableDirectory;

		if (relocations.Size == 0 || !Contains(section, relocations.RelativeVirtualAddress))
			return false;

		int directoryCount = image.ReadDirectoryCount();

		for (int index = 0; index < directoryCount; index++)
		{
			if (index is PeImage.SecurityDirectoryIndex or BaseRelocationDirectoryIndex)
				continue;

			if (image.ReadDirectory(index) is { Size: > 0 } directory && Contains(section, directory.RelativeVirtualAddress))
				return false;
		}

		return !DebugDataIsIn(image, section);
	}

	private static bool DebugDataIsIn(PeImage image, SectionHeader section)
	{
		DirectoryEntry debug = image.PeHeader.DebugTableDirectory;

		if (debug.Size == 0 || !image.Headers.TryGetDirectoryOffset(debug, out int offset))
			return false;

		for (int i = 0; i < debug.Size / DebugEntryLength; i++)
		{
			int entry = offset + (i * DebugEntryLength);

			if (entry < 0 || entry > image.Bytes.Length - DebugEntryLength)
				break;

			// The address of the raw data of an entry is a relative virtual address, and its file offset follows it.
			if (Contains(section, BinaryPrimitives.ReadInt32LittleEndian(image.Bytes.AsSpan(entry + 20))))
				return true;
		}

		return false;
	}

	private static bool Contains(SectionHeader section, int address) =>
		address >= section.VirtualAddress && address < (long)section.VirtualAddress + Math.Max(section.VirtualSize, section.SizeOfRawData);

	/// <summary>
	/// Writes the resource section at its address, and moves the sections behind it up by <paramref name="followerShift"/>
	/// addresses when the section outgrew the space in front of them.
	/// </summary>
	/// <param name="keepsRawSize">
	/// Whether the section keeps its raw size, padded with zeros, so that no byte behind it moves; the tree must fit in it.
	/// </param>
	private static byte[] WriteInPlace(
		PeImage image,
		SectionHeader section,
		ImagePlacement extents,
		byte[] tree,
		int followerShift,
		bool isLast,
		bool keepsRawSize = false
	)
	{
		byte[] bytes = image.Bytes;
		PEHeader peHeader = image.PeHeader;

		int newRawSize = keepsRawSize ? section.SizeOfRawData : PeImageOperations.Align(tree.Length, peHeader.FileAlignment);
		int delta = newRawSize - section.SizeOfRawData;

		byte[] result = new byte[bytes.Length + delta];

		bytes.AsSpan(0, extents.OldStart).CopyTo(result);
		tree.CopyTo(result, extents.OldStart);
		bytes.AsSpan(extents.OldEnd).CopyTo(result.AsSpan(extents.OldStart + newRawSize));

		// The loader needs the next section to start where the aligned size of this one ends, so a section that shrank keeps its range.
		int virtualSize = isLast || followerShift != 0 ? tree.Length : Math.Max(tree.Length, extents.NextAddress - section.VirtualAddress);

		// A section that keeps its raw size keeps at least its old range, which the loader mapped that raw data into before.
		if (keepsRawSize)
			virtualSize = Math.Max(virtualSize, section.VirtualSize);

		int resourceEnd = section.VirtualAddress + PeImageOperations.Align(virtualSize, peHeader.SectionAlignment);

		PatchHeaders(
			image,
			result,
			old: section,

			placement: new ResourcePlacement(
				VirtualSize: virtualSize,
				DirectorySize: tree.Length,
				RawSize: newRawSize,
				Address: section.VirtualAddress,
				RawStart: extents.OldStart,
				ImageSize: followerShift > 0 ? peHeader.SizeOfImage + followerShift : isLast ? resourceEnd : 0,
				followerShift
			),

			map: offset => offset >= extents.OldEnd ? offset + delta : offset
		);

		return result;
	}

	/// <summary>
	/// Writes the resource section behind the last section, and leaves its old address range as an empty section.
	/// </summary>
	private static byte[] WriteBehindLast(PeImage image, SectionHeader section, ImagePlacement extents, ResourceDirectory resources)
	{
		byte[] bytes = image.Bytes;
		PEHeader peHeader = image.PeHeader;

		int newAddress = PeImageOperations.Align(extents.ImageEnd, peHeader.SectionAlignment);
		byte[] tree = resources.Serialize((uint)newAddress);

		int newRawSize = PeImageOperations.Align(tree.Length, peHeader.FileAlignment);
		int oldRawSize = section.SizeOfRawData;
		int newStart = extents.OldStart + (extents.RawEnd - extents.OldEnd);

		byte[] result = new byte[bytes.Length - oldRawSize + newRawSize];

		bytes.AsSpan(0, extents.OldStart).CopyTo(result);
		bytes.AsSpan(extents.OldEnd, extents.RawEnd - extents.OldEnd).CopyTo(result.AsSpan(extents.OldStart));

		tree.CopyTo(result, newStart);
		bytes.AsSpan(extents.RawEnd).CopyTo(result.AsSpan(newStart + newRawSize));

		PatchHeaders(
			image,
			result,
			old: section,

			placement: new ResourcePlacement(
				VirtualSize: tree.Length,
				DirectorySize: tree.Length,
				RawSize: newRawSize,
				Address: newAddress,
				newStart,
				ImageSize: newAddress + PeImageOperations.Align(tree.Length, peHeader.SectionAlignment),
				FollowerShift: 0
			),

			map: offset =>
				offset < extents.OldEnd ? offset
				: offset < extents.RawEnd ? offset - oldRawSize
				: offset - oldRawSize + newRawSize
		);

		return result;
	}

	private static void PatchHeaders(PeImage image, byte[] result, SectionHeader old, ResourcePlacement placement, Func<int, int> map)
	{
		PEHeaders headers = image.Headers;
		PEHeader peHeader = image.PeHeader;

		int optional = image.OptionalHeader;
		int directories = image.DirectoryTable;
		int sectionTable = image.SectionTable;
		int count = headers.SectionHeaders.Length;

		// The rewritten image can end before a section table that a forged size of the optional header points at.
		if (directories > result.Length || sectionTable < directories || sectionTable + ((long)count * PeImageOperations.SectionHeaderLength) > result.Length)
			throw new InvalidDataException("The section table lies outside the file.");

		int directoryCount = BinaryPrimitives.ReadInt32LittleEndian(result.AsSpan(directories - 4));

		var entries = new List<byte[]>(count);

		for (int i = 0; i < count; i++)
		{
			byte[] entry = result.AsSpan(sectionTable + (i * PeImageOperations.SectionHeaderLength), PeImageOperations.SectionHeaderLength).ToArray();

			if (i != image.ResourceSection)
			{
				PeImageOperations.MapField(entry.AsSpan(20), map);
				PeImageOperations.MapField(entry.AsSpan(24), map);
				PeImageOperations.MapField(entry.AsSpan(28), map);

				if (placement.FollowerShift != 0 && headers.SectionHeaders[i].VirtualAddress > old.VirtualAddress)
					BinaryPrimitives.WriteInt32LittleEndian(entry.AsSpan(12), headers.SectionHeaders[i].VirtualAddress + placement.FollowerShift);
			}

			entries.Add(entry);
		}

		byte[] resource = entries[image.ResourceSection];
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
			entries[image.ResourceSection] = gap;
			entries.Add(resource);
			BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(headers.CoffHeaderStartOffset + 2), (ushort)(count + 1));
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
			ShiftDirectories(image, result, directories, Math.Min(directoryCount, 16), old, placement.FollowerShift);

		Span<byte> resourceDirectory = result.AsSpan(directories + (ResourceDirectoryIndex * 8));

		BinaryPrimitives.WriteInt32LittleEndian(resourceDirectory, placement.Address);
		BinaryPrimitives.WriteInt32LittleEndian(resourceDirectory[4..], placement.DirectorySize);

		PeImageOperations.MapField(result.AsSpan(headers.CoffHeaderStartOffset + 8), map);

		if (directoryCount > DebugDirectoryIndex)
			PeImageOperations.MapDebugEntries(result, headers, peHeader.DebugTableDirectory, map);

		PeImageOperations.RefreshChecksum(result, optional, peHeader.CheckSum);
	}

	/// <summary>Moves the address of each directory that lies in a section that moved up with the shift of that section.</summary>
	private static void ShiftDirectories(PeImage image, byte[] result, int directories, int count, SectionHeader resource, int shift)
	{
		for (int index = 0; index < count; index++)
		{
			int offset = directories + (index * 8);

			if (index == PeImage.SecurityDirectoryIndex || offset + 8 > result.Length)
				continue;

			int address = BinaryPrimitives.ReadInt32LittleEndian(result.AsSpan(offset));

			if (address != 0 && image.Headers.SectionHeaders.Any(section => section.VirtualAddress > resource.VirtualAddress && Contains(section, address)))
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
