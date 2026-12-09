using System.Buffers.Binary;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Writes resource sections byte by byte, so a test can build the trees that no linker writes: directories that share
/// a subdirectory, directories whose entry tables overlap, and entries that name one name or one payload many times.
/// </summary>
internal static class ResourceTreeTestHelpers
{
	internal const int SectionLength = 0x10000;
	internal const uint HighBit = 0x80000000;

	private const int DirectoryHeaderLength = 16;
	private const int EntryLength = 8;

	/// <summary>The type of the resources that the icon reader enters, which is the type of the icon images.</summary>
	private const uint IconType = 3;

	/// <summary>
	/// Builds a root of <paramref name="entries"/> entries that all list one second level of as many entries, which all list
	/// one third level of as many entries that all list one data entry: the tree has <c>entries</c> to the third power of paths.
	/// </summary>
	internal static byte[] RepeatedSubdirectories(int entries)
	{
		int level = DirectoryHeaderLength + (entries * EntryLength);
		int second = level;
		int third = 2 * level;
		int data = 3 * level;

		byte[] section = new byte[SectionLength];

		WriteDirectory(section, offset: 0, count: entries, entry: _ => (IconType, HighBit | (uint)second));
		WriteDirectory(section, offset: second, count: entries, entry: i => ((uint)i, HighBit | (uint)third));
		WriteDirectory(section, offset: third, count: entries, entry: i => ((uint)i, (uint)data));

		WriteDataEntry(section, offset: data, payload: data + 16, size: 64);

		return section;
	}

	/// <summary>
	/// Builds a root of three entries that list three directories one entry table apart, which all state
	/// 3000 entries over one region of identical entries that name one data entry.
	/// </summary>
	/// <remarks>
	/// Each header takes its entry count from the two entries it lies on, and the three tables overlap, so the tree lists
	/// 9,000 entries in a section that holds fewer than 8,200.
	/// </remarks>
	internal static byte[] OverlappingDirectories()
	{
		const int dataEntry = 3000;
		const int first = 3016;

		byte[] section = new byte[SectionLength];

		WriteDirectory(section, offset: 0, count: 3, entry: i => (IconType, HighBit | (uint)(first + (8 * i))));
		WriteDataEntry(section, offset: dataEntry, payload: 2000, size: 16);

		for (int offset = first; offset + EntryLength <= section.Length; offset += EntryLength)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(section.AsSpan(offset), 1);
			BinaryPrimitives.WriteUInt32LittleEndian(section.AsSpan(offset + 4), dataEntry);
		}

		return section;
	}

	/// <summary>Builds a root of entries that each list their own data entry for one payload of the given size.</summary>
	internal static byte[] DistinctDataEntriesOfOnePayload(int entries, int size)
	{
		const int firstDataEntry = 200;
		const int payload = 1000;

		byte[] section = new byte[SectionLength];

		WriteDirectory(section, offset: 0, count: entries, entry: i => (IconType, (uint)(firstDataEntry + (16 * i))));

		for (int i = 0; i < entries; i++)
			WriteDataEntry(section, offset: firstDataEntry + (16 * i), payload, size);

		return section;
	}

	/// <summary>
	/// Builds a root of entries that each list their own subdirectory with one entry, and every one of these entries lists
	/// the same data entry, so the section holds many directories but one payload.
	/// </summary>
	internal static byte[] OneDataEntryUnderManyDirectories(int entries, int size)
	{
		int firstDirectory = DirectoryHeaderLength + (entries * EntryLength);
		int dataEntry = firstDirectory + (entries * (DirectoryHeaderLength + EntryLength));

		byte[] section = new byte[SectionLength];

		WriteDirectory(
			section,
			offset: 0,
			count: entries,
			entry: i => (IconType, HighBit | (uint)(firstDirectory + (i * (DirectoryHeaderLength + EntryLength))))
		);

		for (int i = 0; i < entries; i++)
			WriteDirectory(section, offset: firstDirectory + (i * (DirectoryHeaderLength + EntryLength)), count: 1, entry: _ => (0, (uint)dataEntry));

		WriteDataEntry(section, offset: dataEntry, payload: dataEntry + 16, size);

		return section;
	}

	/// <summary>
	/// Builds a section of 256 KiB whose root lists named entries that each name another place of a field of long names, so
	/// the names overlap and every one of them is as long as the field allows.
	/// </summary>
	internal static byte[] OverlappingNames(int entries)
	{
		const int dataEntry = 20000;
		const int field = 0x10000;

		byte[] section = new byte[4 * SectionLength];

		WriteDirectory(section, offset: 0, count: entries, entry: i => (HighBit | (uint)(field + (2 * i)), dataEntry), named: true);
		WriteDataEntry(section, offset: dataEntry, payload: dataEntry + 16, size: 8);

		// Every name of the field states 16,384 characters, which is 32 KiB of text.
		for (int offset = field; offset + 2 <= section.Length; offset += 2)
			BinaryPrimitives.WriteUInt16LittleEndian(section.AsSpan(offset), 0x4000);

		return section;
	}

	/// <summary>Builds a root of one icon entry and one entry of another type, whose subdirectory lies outside the section.</summary>
	internal static byte[] BrokenSubtreeOfAnotherType()
	{
		byte[] section = new byte[SectionLength];

		WriteDirectory(section, offset: 0, count: 2, entry: i => i == 0 ? (IconType, HighBit | 100) : (99, HighBit | 0x00FFFFFF));
		WriteDirectory(section, offset: 100, count: 1, entry: _ => (0, 200));

		WriteDataEntry(section, offset: 200, payload: 300, size: 8);

		return section;
	}

	/// <summary>Builds a root of one entry whose subdirectory lists the root as its own entry.</summary>
	internal static byte[] SubdirectoryThatListsTheRoot()
	{
		byte[] section = new byte[SectionLength];

		WriteDirectory(section, offset: 0, count: 1, entry: _ => (IconType, HighBit | 100));
		WriteDirectory(section, offset: 100, count: 1, entry: _ => (0, HighBit | 0));

		return section;
	}

	/// <summary>Writes a directory header and its entry table.</summary>
	internal static void WriteDirectory(byte[] section, int offset, int count, Func<int, (uint NameOrId, uint Target)> entry, bool named = false)
	{
		Span<byte> header = section.AsSpan(offset);

		BinaryPrimitives.WriteUInt16LittleEndian(header[12..], (ushort)(named ? count : 0));
		BinaryPrimitives.WriteUInt16LittleEndian(header[14..], (ushort)(named ? 0 : count));

		for (int i = 0; i < count; i++)
		{
			(uint nameOrId, uint target) = entry(i);

			BinaryPrimitives.WriteUInt32LittleEndian(header[(DirectoryHeaderLength + (i * EntryLength))..], nameOrId);
			BinaryPrimitives.WriteUInt32LittleEndian(header[(DirectoryHeaderLength + (i * EntryLength) + 4)..], target);
		}
	}

	/// <summary>Writes a data entry for a payload at an offset of the section; the address is that of the default layout.</summary>
	internal static void WriteDataEntry(byte[] section, int offset, int payload, int size)
	{
		Span<byte> entry = section.AsSpan(offset);

		BinaryPrimitives.WriteUInt32LittleEndian(entry, (uint)(PeImageTestHelpers.ResourceAddress + payload));
		BinaryPrimitives.WriteUInt32LittleEndian(entry[4..], (uint)size);
	}
}
