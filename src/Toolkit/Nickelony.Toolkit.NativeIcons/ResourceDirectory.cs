using System.Buffers.Binary;
using System.Text;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// A directory of the resource tree of a PE image, which has three levels: the type, the name and the language.
/// </summary>
/// <remarks>
/// The entries stay in the order the loader searches: the named entries by name, then the numbered entries by number.
/// </remarks>
internal sealed class ResourceDirectory
{
	private const int DirectoryHeaderLength = 16;
	private const int EntryLength = 8;
	private const int DataEntryLength = 16;

	private const uint HighBit = 0x80000000;
	private const int MaxDepth = 3;

	private readonly List<ResourceEntry> _entries = [];

	internal IReadOnlyList<ResourceEntry> Entries => _entries;

	/// <summary>Parses the tree that starts at an offset of the section data.</summary>
	/// <param name="section">The bytes of the resource section, from the start of the section.</param>
	/// <param name="sectionRva">The relative virtual address of the first byte of <paramref name="section"/>.</param>
	/// <param name="treeOffset">The offset of the root directory in <paramref name="section"/>.</param>
	/// <exception cref="InvalidDataException">
	/// The tree points outside the section or nests deeper than three levels.
	/// </exception>
	internal static ResourceDirectory Parse(ReadOnlySpan<byte> section, uint sectionRva, int treeOffset) =>
		ParseDirectory(section, sectionRva, treeOffset, offset: treeOffset, depth: 1);

	internal ResourceDirectory? FindDirectory(ResourceKey key) => Find(key)?.Directory;

	internal ResourceEntry? Find(ResourceKey key)
	{
		foreach (ResourceEntry entry in _entries)
		{
			if (entry.Key == key)
				return entry;
		}

		return null;
	}

	internal ResourceDirectory GetOrAddDirectory(ResourceKey key)
	{
		if (FindDirectory(key) is { } existing)
			return existing;

		var directory = new ResourceDirectory();
		Replace(new ResourceEntry(key, directory));

		return directory;
	}

	internal void Replace(ResourceEntry entry)
	{
		Remove(entry.Key);
		_entries.Add(entry);
		_entries.Sort(CompareEntries);
	}

	internal void Remove(ResourceKey key) => _entries.RemoveAll(entry => entry.Key == key);

	/// <summary>Writes the tree so that its first byte is the root directory.</summary>
	/// <param name="sectionRva">
	/// The relative virtual address that the first byte of the result takes in the image.
	/// </param>
	internal byte[] Serialize(uint sectionRva)
	{
		var directories = new List<ResourceDirectory> { this };
		var leaves = new List<ResourceLeaf>();
		var names = new List<string>();

		for (int i = 0; i < directories.Count; i++)
		{
			foreach (ResourceEntry entry in directories[i]._entries)
			{
				if (entry.Key.Name is { } name && !names.Contains(name))
					names.Add(name);

				if (entry.Directory is { } child)
					directories.Add(child);
				else if (entry.Leaf is { } leaf)
					leaves.Add(leaf);
			}
		}

		var directoryOffsets = new Dictionary<ResourceDirectory, int>(ReferenceEqualityComparer.Instance);
		var leafEntryOffsets = new Dictionary<ResourceLeaf, int>(ReferenceEqualityComparer.Instance);
		var leafDataOffsets = new Dictionary<ResourceLeaf, int>(ReferenceEqualityComparer.Instance);
		var nameOffsets = new Dictionary<string, int>();

		int position = 0;

		foreach (ResourceDirectory directory in directories)
		{
			directoryOffsets[directory] = position;
			position += DirectoryHeaderLength + (directory._entries.Count * EntryLength);
		}

		foreach (ResourceLeaf leaf in leaves)
		{
			leafEntryOffsets[leaf] = position;
			position += DataEntryLength;
		}

		foreach (string name in names)
		{
			nameOffsets[name] = position;
			position = Align4(position + 2 + (name.Length * 2));
		}

		foreach (ResourceLeaf leaf in leaves)
		{
			leafDataOffsets[leaf] = position;
			position = Align4(position + leaf.Data.Length);
		}

		byte[] bytes = new byte[position];
		Span<byte> span = bytes;

		foreach (ResourceDirectory directory in directories)
		{
			Span<byte> header = span[directoryOffsets[directory]..];
			int named = directory._entries.Count(entry => entry.Key.IsNamed);

			BinaryPrimitives.WriteUInt16LittleEndian(header[12..], (ushort)named);
			BinaryPrimitives.WriteUInt16LittleEndian(header[14..], (ushort)(directory._entries.Count - named));

			for (int i = 0; i < directory._entries.Count; i++)
			{
				ResourceEntry entry = directory._entries[i];
				Span<byte> slot = header[(DirectoryHeaderLength + (i * EntryLength))..];

				BinaryPrimitives.WriteUInt32LittleEndian(slot, entry.Key.Name is { } name ? HighBit | (uint)nameOffsets[name] : (uint)entry.Key.Id);

				BinaryPrimitives.WriteUInt32LittleEndian(slot[4..], TargetOf(entry, directoryOffsets, leafEntryOffsets));
			}
		}

		foreach (ResourceLeaf leaf in leaves)
		{
			Span<byte> slot = span[leafEntryOffsets[leaf]..];

			BinaryPrimitives.WriteUInt32LittleEndian(slot, sectionRva + (uint)leafDataOffsets[leaf]);
			BinaryPrimitives.WriteUInt32LittleEndian(slot[4..], (uint)leaf.Data.Length);
			BinaryPrimitives.WriteUInt32LittleEndian(slot[8..], (uint)leaf.CodePage);

			leaf.Data.CopyTo(span[leafDataOffsets[leaf]..]);
		}

		foreach (string name in names)
		{
			Span<byte> slot = span[nameOffsets[name]..];

			BinaryPrimitives.WriteUInt16LittleEndian(slot, (ushort)name.Length);
			Encoding.Unicode.GetBytes(name, slot[2..]);
		}

		return bytes;
	}

	private static uint TargetOf(
		ResourceEntry entry,
		Dictionary<ResourceDirectory, int> directoryOffsets,
		Dictionary<ResourceLeaf, int> leafEntryOffsets
	)
	{
		if (entry.Directory is { } child)
			return HighBit | (uint)directoryOffsets[child];

		return entry.Leaf is { } leaf ? (uint)leafEntryOffsets[leaf] : 0;
	}

	private static int Align4(int value) => (value + 3) & ~3;

	private static int CompareEntries(ResourceEntry left, ResourceEntry right)
	{
		if (left.Key.IsNamed != right.Key.IsNamed)
			return left.Key.IsNamed ? -1 : 1;

		return left.Key.IsNamed
			? string.Compare(left.Key.Name, right.Key.Name, StringComparison.OrdinalIgnoreCase)
			: left.Key.Id.CompareTo(right.Key.Id);
	}

	private static ResourceDirectory ParseDirectory(ReadOnlySpan<byte> section, uint sectionRva, int treeOffset, int offset, int depth)
	{
		if (depth > MaxDepth)
			throw new InvalidDataException("The resource tree is nested deeper than three levels.");

		if (offset < 0 || offset > section.Length - DirectoryHeaderLength)
			throw new InvalidDataException("A resource directory points outside the resource section.");

		int count =
			BinaryPrimitives.ReadUInt16LittleEndian(section[(offset + 12)..]) + BinaryPrimitives.ReadUInt16LittleEndian(section[(offset + 14)..]);

		if (count > (section.Length - offset - DirectoryHeaderLength) / EntryLength)
			throw new InvalidDataException("A resource directory lists more entries than the section holds.");

		var directory = new ResourceDirectory();

		for (int i = 0; i < count; i++)
		{
			int slot = offset + DirectoryHeaderLength + (i * EntryLength);

			uint nameOrId = BinaryPrimitives.ReadUInt32LittleEndian(section[slot..]);
			uint target = BinaryPrimitives.ReadUInt32LittleEndian(section[(slot + 4)..]);

			ResourceKey key =
				(nameOrId & HighBit) != 0
					? new ResourceKey(0, ReadName(section, treeOffset + (int)(nameOrId & ~HighBit)))
					: ResourceKey.ForId((int)nameOrId);

			if ((target & HighBit) != 0)
			{
				directory._entries.Add(
					new ResourceEntry(
						key,
						ParseDirectory(section, sectionRva, treeOffset, offset: treeOffset + (int)(target & ~HighBit), depth: depth + 1)
					)
				);
			}
			else
			{
				directory._entries.Add(new ResourceEntry(key, ReadLeaf(section, sectionRva, treeOffset + (int)target)));
			}
		}

		directory._entries.Sort(CompareEntries);
		return directory;
	}

	private static string ReadName(ReadOnlySpan<byte> section, int offset)
	{
		if (offset < 0 || offset > section.Length - 2)
			throw new InvalidDataException("A resource name points outside the resource section.");

		int length = BinaryPrimitives.ReadUInt16LittleEndian(section[offset..]);

		if (length * 2 > section.Length - offset - 2)
			throw new InvalidDataException("A resource name is longer than the resource section.");

		return Encoding.Unicode.GetString(section.Slice(offset + 2, length * 2));
	}

	private static ResourceLeaf ReadLeaf(ReadOnlySpan<byte> section, uint sectionRva, int offset)
	{
		if (offset < 0 || offset > section.Length - DataEntryLength)
			throw new InvalidDataException("A resource data entry points outside the resource section.");

		uint rva = BinaryPrimitives.ReadUInt32LittleEndian(section[offset..]);
		uint size = BinaryPrimitives.ReadUInt32LittleEndian(section[(offset + 4)..]);

		int codePage = unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(section[(offset + 8)..]));

		if (rva < sectionRva || (long)rva - sectionRva + size > section.Length)
			throw new InvalidDataException("A resource lies outside the resource section.");

		return new ResourceLeaf(section.Slice((int)(rva - sectionRva), (int)size).ToArray(), codePage);
	}
}
