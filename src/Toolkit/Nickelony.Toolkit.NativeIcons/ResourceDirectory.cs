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
	/// <param name="rootTypes">
	/// The numbers of the resource types to parse, where the other entries of the root are skipped
	/// without being entered; empty parses every entry, as a rewrite needs.
	/// </param>
	/// <returns>The tree, in which two entries that list one data entry hold one <see cref="ResourceLeaf"/>.</returns>
	/// <exception cref="InvalidDataException">
	/// The tree points outside the section, nests deeper than three levels, lists a directory twice,
	/// or lists more entries, names or data than the section holds.
	/// </exception>
	/// <remarks>
	/// A valid tree has no shared or overlapping parts, so the parse counts the entries of each directory,
	/// the bytes of the names and the bytes of the data entries before it follows an entry or copies a byte.
	/// That bounds the time and the memory of the parse by the size of the section.
	/// </remarks>
	internal static ResourceDirectory Parse(ReadOnlySpan<byte> section, uint sectionRva, int treeOffset, ReadOnlySpan<int> rootTypes = default) =>
		new TreeParser(section, sectionRva, treeOffset, rootTypes).ParseDirectory(treeOffset, depth: 1);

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
		var listedLeaves = new HashSet<ResourceLeaf>();
		var names = new List<string>();
		var listedNames = new HashSet<string>();

		for (int i = 0; i < directories.Count; i++)
		{
			foreach (ResourceEntry entry in directories[i]._entries)
			{
				if (entry.Key.Name is { } name && listedNames.Add(name))
					names.Add(name);

				if (entry.Directory is { } child)
					directories.Add(child);
				else if (entry.Leaf is { } leaf && listedLeaves.Add(leaf))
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

	/// <summary>
	/// The state of one parse: the directories, data entries and names it has met, and the totals that bound it.
	/// </summary>
	private ref struct TreeParser
	{
		private readonly ReadOnlySpan<byte> _section;
		private readonly uint _sectionRva;
		private readonly int _treeOffset;
		private readonly ReadOnlySpan<int> _rootTypes;
		private readonly int _maxEntries;

		private readonly HashSet<int> _directories = [];
		private readonly Dictionary<int, ResourceLeaf> _leaves = [];
		private readonly Dictionary<int, string> _names = [];

		private long _entries;
		private long _leafBytes;
		private long _nameBytes;

		internal TreeParser(ReadOnlySpan<byte> section, uint sectionRva, int treeOffset, ReadOnlySpan<int> rootTypes)
		{
			_section = section;
			_sectionRva = sectionRva;
			_treeOffset = treeOffset;
			_rootTypes = rootTypes;
			_maxEntries = section.Length / EntryLength;
		}

		internal ResourceDirectory ParseDirectory(int offset, int depth)
		{
			if (depth > MaxDepth)
				throw new InvalidDataException("The resource tree is nested deeper than three levels.");

			if (offset < 0 || offset > _section.Length - DirectoryHeaderLength)
				throw new InvalidDataException("A resource directory points outside the resource section.");

			// Linkers never share a directory, and a directory listed twice is what multiplies the work of a crafted tree.
			if (!_directories.Add(offset))
				throw new InvalidDataException("A resource directory is listed more than once.");

			int count =
				BinaryPrimitives.ReadUInt16LittleEndian(_section[(offset + 12)..])
				+ BinaryPrimitives.ReadUInt16LittleEndian(_section[(offset + 14)..]);

			if (count > (_section.Length - offset - DirectoryHeaderLength) / EntryLength)
				throw new InvalidDataException("A resource directory lists more entries than the section holds.");

			// The entries of a valid tree lie on disjoint bytes of the section, so the count is checked before any entry is followed.
			_entries += count;

			if (_entries > _maxEntries)
				throw new InvalidDataException("The resource tree lists more entries than its section holds.");

			var directory = new ResourceDirectory();

			for (int i = 0; i < count; i++)
				ParseEntry(directory, slot: offset + DirectoryHeaderLength + (i * EntryLength), depth);

			directory._entries.Sort(CompareEntries);

			return directory;
		}

		private void ParseEntry(ResourceDirectory directory, int slot, int depth)
		{
			uint nameOrId = BinaryPrimitives.ReadUInt32LittleEndian(_section[slot..]);
			uint target = BinaryPrimitives.ReadUInt32LittleEndian(_section[(slot + 4)..]);

			bool named = (nameOrId & HighBit) != 0;

			if (depth == 1 && _rootTypes.Length > 0 && (named || !_rootTypes.Contains((int)nameOrId)))
				return;

			ResourceKey key = named ? new ResourceKey(0, ReadName(_treeOffset + (int)(nameOrId & ~HighBit))) : ResourceKey.ForId((int)nameOrId);

			if ((target & HighBit) != 0)
				directory._entries.Add(new ResourceEntry(key, ParseDirectory(_treeOffset + (int)(target & ~HighBit), depth + 1)));
			else
				directory._entries.Add(new ResourceEntry(key, ReadLeaf(_treeOffset + (int)target)));
		}

		private string ReadName(int offset)
		{
			if (_names.TryGetValue(offset, out string? known))
				return known;

			if (offset < 0 || offset > _section.Length - 2)
				throw new InvalidDataException("A resource name points outside the resource section.");

			int length = BinaryPrimitives.ReadUInt16LittleEndian(_section[offset..]);

			if (length * 2 > _section.Length - offset - 2)
				throw new InvalidDataException("A resource name is longer than the resource section.");

			// The names of a valid tree are disjoint, whereas crafted names may overlap and each state the longest length that fits.
			_nameBytes += length * 2;

			if (_nameBytes > _section.Length)
				throw new InvalidDataException("The resource names are longer than the resource section.");

			string name = Encoding.Unicode.GetString(_section.Slice(offset + 2, length * 2));

			_names.Add(offset, name);

			return name;
		}

		private ResourceLeaf ReadLeaf(int offset)
		{
			if (_leaves.TryGetValue(offset, out ResourceLeaf? known))
				return known;

			if (offset < 0 || offset > _section.Length - DataEntryLength)
				throw new InvalidDataException("A resource data entry points outside the resource section.");

			uint rva = BinaryPrimitives.ReadUInt32LittleEndian(_section[offset..]);
			uint size = BinaryPrimitives.ReadUInt32LittleEndian(_section[(offset + 4)..]);

			int codePage = unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(_section[(offset + 8)..]));

			if (rva < _sectionRva || (long)rva - _sectionRva + size > _section.Length)
				throw new InvalidDataException("A resource lies outside the resource section.");

			// The payloads of a valid tree do not overlap, so the data that a tree keeps cannot pass the section.
			_leafBytes += size;

			if (_leafBytes > _section.Length)
				throw new InvalidDataException("The resources hold more data than the resource section holds.");

			var leaf = new ResourceLeaf(_section.Slice((int)(rva - _sectionRva), (int)size).ToArray(), codePage);

			_leaves.Add(offset, leaf);

			return leaf;
		}
	}
}
