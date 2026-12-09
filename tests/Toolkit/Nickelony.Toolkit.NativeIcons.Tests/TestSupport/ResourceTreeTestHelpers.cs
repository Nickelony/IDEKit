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
	private const uint GroupIconType = 14;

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

	/// <summary>
	/// Builds a root of entries that each list their own data entry; the payload of each starts <paramref name="payloadStep"/>
	/// bytes after the one before it, so a step of zero names one range from every data entry, as a resource compiler does for
	/// an icon that two ids share, and any other step names ranges that overlap.
	/// </summary>
	internal static byte[] DataEntriesOnPayloads(int entries, int size, int payloadStep)
	{
		const int firstDataEntry = 200;
		const int payload = 1000;

		byte[] section = new byte[SectionLength];

		WriteDirectory(section, offset: 0, count: entries, entry: i => (IconType, (uint)(firstDataEntry + (16 * i))));

		for (int i = 0; i < entries; i++)
			WriteDataEntry(section, offset: firstDataEntry + (16 * i), payload: payload + (payloadStep * i), size);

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

	/// <summary>
	/// Builds a root of one group icon entry whose subdirectory lists many named entries over a few identical long names, so
	/// the names are as long as the section allows and every comparison of two of them reads all its characters.
	/// </summary>
	internal static byte[] IdenticalLongNames(int entries, int names)
	{
		const int dataEntry = 32;
		const int directory = 100;
		const int nameLength = 0xFFFF;

		int field = directory + DirectoryHeaderLength + (entries * EntryLength);
		int nameBytes = 2 + (nameLength * 2);

		byte[] section = new byte[field + (names * nameBytes)];

		WriteDirectory(section, offset: 0, count: 1, entry: _ => (GroupIconType, HighBit | directory));

		WriteDataEntry(section, offset: dataEntry, payload: 60, size: 8);

		WriteDirectory(
			section,
			offset: directory,
			count: entries,
			entry: i => (HighBit | (uint)(field + ((i % names) * nameBytes)), dataEntry),
			named: true
		);

		for (int name = 0; name < names; name++)
		{
			Span<byte> text = section.AsSpan(field + (name * nameBytes));

			BinaryPrimitives.WriteUInt16LittleEndian(text, nameLength);

			for (int i = 0; i < nameLength; i++)
				BinaryPrimitives.WriteUInt16LittleEndian(text[(2 + (i * 2))..], 0x00E9);
		}

		return section;
	}

	/// <summary>
	/// Builds a root of directories of 65,535 entries each, which all list one data entry; the section holds more than a million
	/// entries in less than the 8 bytes each that the section could hold at most.
	/// </summary>
	internal static byte[] ManyEntriesUnderManyDirectories(int directories)
	{
		const int perDirectory = 0xFFFF;

		int dataEntry = DirectoryHeaderLength + (directories * EntryLength);
		int first = dataEntry + 32;
		int length = DirectoryHeaderLength + (perDirectory * EntryLength);

		byte[] section = new byte[first + (directories * length)];

		WriteDirectory(section, offset: 0, count: directories, entry: i => (IconType, HighBit | (uint)(first + (i * length))));

		WriteDataEntry(section, offset: dataEntry, payload: dataEntry + 16, size: 8);

		for (int i = 0; i < directories; i++)
			WriteDirectory(section, offset: first + (i * length), count: perDirectory, entry: n => ((uint)n, (uint)dataEntry));

		return section;
	}

	/// <summary>
	/// Builds an icon directory of 65,535 named and 65,535 numbered entries, none of them of id 2, and a first group icon that
	/// lists 65,535 images that all name id 2, so every image looks the whole icon directory through.
	/// </summary>
	internal static byte[] ImagesOfAnIconThatIsNotThere()
	{
		const int count = 0xFFFF;
		const int icons = 64;

		int groups = icons + DirectoryHeaderLength + (2 * count * EntryLength);
		int language = groups + 24;
		int groupEntry = language + 24;
		int iconEntry = groupEntry + 16;
		int name = iconEntry + 16;
		int payload = name + 4;
		int groupLength = 6 + (14 * count);

		byte[] section = new byte[payload + groupLength];

		WriteDirectory(section, offset: 0, count: 2, entry: i => i == 0 ? (IconType, HighBit | icons) : (GroupIconType, HighBit | (uint)groups));

		WriteMixedDirectory(
			section,
			offset: icons,
			named: count,
			numbered: count,
			entry: i => i < count ? (HighBit | (uint)name, (uint)iconEntry) : ((uint)(100 + i), (uint)iconEntry)
		);

		WriteDirectory(section, offset: groups, count: 1, entry: _ => (1, HighBit | (uint)language));
		WriteDirectory(section, offset: language, count: 1, entry: _ => (0, (uint)groupEntry));

		WriteDataEntry(section, offset: groupEntry, payload, size: groupLength);
		WriteDataEntry(section, offset: iconEntry, payload, size: 8);

		WriteGroupIcon(section.AsSpan(payload, groupLength), count, imageId: _ => 2);

		return section;
	}

	/// <summary>
	/// Builds a group directory of many groups that each have their own language directory and all list one data entry, which
	/// is a group icon of 65,535 images.
	/// </summary>
	internal static byte[] GroupsThatShareOneGroupIcon(int groups)
	{
		const int count = 0xFFFF;

		int directory = 32;
		int language = directory + DirectoryHeaderLength + (groups * EntryLength);
		int dataEntry = language + (groups * 24);
		int payload = dataEntry + 16;
		int groupLength = 6 + (14 * count);

		byte[] section = new byte[payload + groupLength];

		WriteDirectory(section, offset: 0, count: 1, entry: _ => (GroupIconType, HighBit | (uint)directory));
		WriteDirectory(section, offset: directory, count: groups, entry: i => ((uint)(i + 1), HighBit | (uint)(language + (i * 24))));

		for (int i = 0; i < groups; i++)
			WriteDirectory(section, offset: language + (i * 24), count: 1, entry: _ => (0, (uint)dataEntry));

		WriteDataEntry(section, offset: dataEntry, payload, size: groupLength);

		WriteGroupIcon(section.AsSpan(payload, groupLength), count, imageId: i => i + 1);

		return section;
	}

	/// <summary>
	/// Builds an icon directory of numbered ids from 1 up, behind the same number of named entries, and one group icon of one
	/// image that names id 0, so the ids that a replacement searches for a free one are all taken.
	/// </summary>
	internal static byte[] IconIdsBehindNamedEntries(int ids)
	{
		const int icons = 96;

		int groups = icons + DirectoryHeaderLength + (2 * ids * EntryLength);
		int language = groups + 24;
		int groupEntry = language + 24;
		int iconEntry = groupEntry + 16;
		int name = iconEntry + 16;
		int payload = name + 4;

		byte[] section = new byte[payload + 20];

		WriteDirectory(section, offset: 0, count: 2, entry: i => i == 0 ? (IconType, HighBit | icons) : (GroupIconType, HighBit | (uint)groups));

		WriteMixedDirectory(
			section,
			offset: icons,
			named: ids,
			numbered: ids,
			entry: i => i < ids ? (HighBit | (uint)name, (uint)iconEntry) : ((uint)(i - ids + 1), (uint)iconEntry)
		);

		WriteDirectory(section, offset: groups, count: 1, entry: _ => (1, HighBit | (uint)language));
		WriteDirectory(section, offset: language, count: 1, entry: _ => (0, (uint)groupEntry));

		WriteDataEntry(section, offset: groupEntry, payload, size: 20);
		WriteDataEntry(section, offset: iconEntry, payload, size: 8);

		WriteGroupIcon(section.AsSpan(payload, 20), count: 1, imageId: _ => 0);

		return section;
	}

	/// <summary>
	/// Builds an icon directory of ids from 1 up and a group icon that lists them all, so a replacement removes every one of
	/// the ids.
	/// </summary>
	internal static byte[] GroupIconThatListsEveryIcon(int ids)
	{
		const int icons = 64;

		int groups = icons + DirectoryHeaderLength + (ids * EntryLength);
		int language = groups + 24;
		int groupEntry = language + 24;
		int iconEntry = groupEntry + 16;
		int payload = iconEntry + 16;
		int groupLength = 6 + (14 * ids);

		byte[] section = new byte[payload + groupLength];

		WriteDirectory(section, offset: 0, count: 2, entry: i => i == 0 ? (IconType, HighBit | icons) : (GroupIconType, HighBit | (uint)groups));
		WriteDirectory(section, offset: icons, count: ids, entry: i => ((uint)(i + 1), (uint)iconEntry));
		WriteDirectory(section, offset: groups, count: 1, entry: _ => (1, HighBit | (uint)language));
		WriteDirectory(section, offset: language, count: 1, entry: _ => (0, (uint)groupEntry));

		WriteDataEntry(section, offset: groupEntry, payload, size: groupLength);
		WriteDataEntry(section, offset: iconEntry, payload, size: 8);

		WriteGroupIcon(section.AsSpan(payload, groupLength), ids, imageId: i => i + 1);

		return section;
	}

	/// <summary>
	/// Builds an icon directory of <paramref name="ids"/> icons that each have a language directory and their own data entry, all
	/// of them for one payload, which is how a resource compiler lists an image that several ids share.
	/// </summary>
	internal static byte[] IconsOnSharedPayload(int ids, int size)
	{
		const int icons = 32;

		int languages = icons + DirectoryHeaderLength + (ids * EntryLength);
		int dataEntries = languages + (ids * 24);
		int payload = dataEntries + (ids * 16);

		byte[] section = new byte[payload + size];

		WriteDirectory(section, offset: 0, count: 1, entry: _ => (IconType, HighBit | icons));
		WriteDirectory(section, offset: icons, count: ids, entry: i => ((uint)(93 + i), HighBit | (uint)(languages + (i * 24))));

		for (int i = 0; i < ids; i++)
		{
			WriteDirectory(section, offset: languages + (i * 24), count: 1, entry: _ => (0, (uint)(dataEntries + (i * 16))));
			WriteDataEntry(section, offset: dataEntries + (i * 16), payload, size);
		}

		return section;
	}

	/// <summary>
	/// Builds one icon directory of <paramref name="entries"/> entries, each with its own data entry, that all list one payload,
	/// so the section charges the payload once and a rewrite has to place it once, not once for every entry.
	/// </summary>
	internal static byte[] DataEntriesOnOneLargePayload(int entries, int size)
	{
		const int icons = 32;

		int dataEntries = icons + DirectoryHeaderLength + (entries * EntryLength);
		int payload = dataEntries + (entries * 16);

		byte[] section = new byte[payload + size];

		WriteDirectory(section, offset: 0, count: 1, entry: _ => (IconType, HighBit | icons));

		WriteDirectory(section, offset: icons, count: entries, entry: i => ((uint)i, (uint)(dataEntries + (i * 16))));

		for (int i = 0; i < entries; i++)
			WriteDataEntry(section, offset: dataEntries + (i * 16), payload, size);

		return section;
	}

	/// <summary>Writes a directory whose first entries are named and whose later entries are numbered.</summary>
	internal static void WriteMixedDirectory(byte[] section, int offset, int named, int numbered, Func<int, (uint NameOrId, uint Target)> entry)
	{
		Span<byte> header = section.AsSpan(offset);

		BinaryPrimitives.WriteUInt16LittleEndian(header[12..], (ushort)named);
		BinaryPrimitives.WriteUInt16LittleEndian(header[14..], (ushort)numbered);

		for (int i = 0; i < named + numbered; i++)
		{
			(uint nameOrId, uint target) = entry(i);

			BinaryPrimitives.WriteUInt32LittleEndian(header[(DirectoryHeaderLength + (i * EntryLength))..], nameOrId);
			BinaryPrimitives.WriteUInt32LittleEndian(header[(DirectoryHeaderLength + (i * EntryLength) + 4)..], target);
		}
	}

	/// <summary>Writes the data of a group icon of the given number of images, each of which names an icon id.</summary>
	internal static void WriteGroupIcon(Span<byte> group, int count, Func<int, int> imageId)
	{
		BinaryPrimitives.WriteUInt16LittleEndian(group[2..], 1);
		BinaryPrimitives.WriteUInt16LittleEndian(group[4..], (ushort)count);

		for (int i = 0; i < count; i++)
			BinaryPrimitives.WriteUInt16LittleEndian(group[(6 + (i * 14) + 12)..], (ushort)imageId(i));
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
