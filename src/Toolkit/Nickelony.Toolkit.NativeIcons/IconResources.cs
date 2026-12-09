using System.Buffers.Binary;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>Reads and replaces the application icon in the resource tree of a PE image.</summary>
/// <remarks>
/// The application icon is the first group icon of the tree, which is the one the shell shows for the file.
/// A group lists the images of the icon, and each image is a separate icon resource that the group names by number.
/// </remarks>
internal static class IconResources
{
	private const int IconResourceType = 3;
	private const int GroupIconResourceType = 14;
	private const int GroupHeaderLength = 6;
	private const int GroupEntryLength = 14;
	private const int NeutralLanguage = 0;

	/// <summary>
	/// The resource types that reading the application icon needs: the icon images and the group icons.
	/// </summary>
	internal static ReadOnlySpan<int> ReadTypes => [IconResourceType, GroupIconResourceType];

	/// <summary>Reads the images of the first group icon.</summary>
	/// <returns>The images, or <see langword="null"/> when the tree holds no group icon with an image.</returns>
	internal static IconImageSet? Extract(ResourceDirectory root)
	{
		if (FirstGroup(root) is not { } group || FirstLeaf(group) is not { } groupLeaf)
			return null;

		byte[] data = groupLeaf.Data;

		if (data.Length < GroupHeaderLength)
			throw new InvalidDataException("The group icon resource is shorter than its header.");

		int count = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4));

		if (data.Length < GroupHeaderLength + (count * GroupEntryLength))
			throw new InvalidDataException("The group icon resource is shorter than its directory.");

		Dictionary<int, ResourceLeaf?> iconLeaves = IndexIcons(root.FindDirectory(ResourceKey.ForId(IconResourceType)));
		var images = new List<IconImage>(count);

		for (int i = 0; i < count; i++)
		{
			ReadOnlySpan<byte> entry = data.AsSpan(GroupHeaderLength + (i * GroupEntryLength), GroupEntryLength);
			int iconId = BinaryPrimitives.ReadUInt16LittleEndian(entry[12..]);

			if (!iconLeaves.TryGetValue(iconId, out ResourceLeaf? iconLeaf) || iconLeaf is null)
				continue;

			images.Add(
				IconImageFactory.Create(
					widthByte: entry[0],
					heightByte: entry[1],
					bitCount: BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]),
					data: iconLeaf.Data
				)
			);
		}

		return images.Count == 0 ? null : new IconImageSet(images);
	}

	/// <summary>
	/// Replaces the images of one group icon, or adds the group icon when the tree has none of that id.
	/// </summary>
	/// <exception cref="ArgumentException">The image ids pass 65535 or belong to another group.</exception>
	/// <remarks>
	/// The group is the first one of the tree unless the options name an id, as <see cref="ChooseGroup"/> describes.
	/// A new group takes the language of the first existing one, and a replaced group keeps its own.
	/// </remarks>
	internal static void Replace(ResourceDirectory root, IconImageSet images, ExecutableIconOptions options)
	{
		IcoCodec.ValidateFits(images);

		ResourceDirectory icons = root.GetOrAddDirectory(ResourceKey.ForId(IconResourceType));
		ResourceDirectory groups = root.GetOrAddDirectory(ResourceKey.ForId(GroupIconResourceType));

		ResourceKey groupKey = ChooseGroup(groups, options);

		int language =
			FirstLanguage(groups.FindDirectory(groupKey))
			?? FirstLanguage(groups.Entries.Count > 0 ? groups.Entries[0].Directory : null)
			?? NeutralLanguage;

		// A group icon that several groups list is read once, whatever its number of images.
		HashSet<int> replacedIds = [];
		HashSet<int> otherIds = [];

		HashSet<byte[]> readByOthers = new(ReferenceEqualityComparer.Instance);

		AddReferencedIconIds(replacedIds, groups.FindDirectory(groupKey), readGroups: new HashSet<byte[]>(ReferenceEqualityComparer.Instance));

		foreach (ResourceEntry other in groups.Entries)
		{
			if (other.Key != groupKey)
				AddReferencedIconIds(otherIds, other.Directory, readByOthers);
		}

		replacedIds.ExceptWith(otherIds);

		if (options.FirstImageId is { } firstId)
		{
			if (firstId + images.Count - 1 > ushort.MaxValue)
				throw new ArgumentException($"The image ids from {firstId} pass {ushort.MaxValue}.", nameof(options));

			foreach (int id in Enumerable.Range(firstId, images.Count))
			{
				if (otherIds.Contains(id))
					throw new ArgumentException($"The image id {id} belongs to another group icon of the file.", nameof(options));
			}
		}

		icons.RemoveNumbered(replacedIds);

		byte[] group = new byte[GroupHeaderLength + (images.Count * GroupEntryLength)];

		BinaryPrimitives.WriteUInt16LittleEndian(group.AsSpan(2), 1);
		BinaryPrimitives.WriteUInt16LittleEndian(group.AsSpan(4), (ushort)images.Count);

		int nextId = 0;
		HashSet<int> takenIds = [.. icons.Entries.Where(entry => !entry.Key.IsNamed).Select(entry => entry.Key.Id)];

		for (int i = 0; i < images.Count; i++)
		{
			IconImage image = images[i];

			if (options.FirstImageId is { } first)
			{
				nextId = first + i;
			}
			else
			{
				do nextId++;
				while (takenIds.Contains(nextId));
			}

			takenIds.Add(nextId);

			var languages = new ResourceDirectory();

			languages.Replace(new ResourceEntry(ResourceKey.ForId(language), new ResourceLeaf(image.Data.ToArray(), 0)));
			icons.Replace(new ResourceEntry(ResourceKey.ForId(nextId), languages));

			Span<byte> entry = group.AsSpan(GroupHeaderLength + (i * GroupEntryLength), GroupEntryLength);

			entry[0] = (byte)(image.Width == IcoCodec.MaxImageSize ? 0 : image.Width);
			entry[1] = (byte)(image.Height == IcoCodec.MaxImageSize ? 0 : image.Height);

			BinaryPrimitives.WriteUInt16LittleEndian(entry[4..], 1);
			BinaryPrimitives.WriteUInt16LittleEndian(entry[6..], (ushort)image.BitsPerPixel);

			BinaryPrimitives.WriteUInt32LittleEndian(entry[8..], (uint)image.Data.Length);
			BinaryPrimitives.WriteUInt16LittleEndian(entry[12..], (ushort)nextId);
		}

		var groupLanguages = new ResourceDirectory();

		groupLanguages.Replace(new ResourceEntry(ResourceKey.ForId(language), new ResourceLeaf(group, 0)));
		groups.Replace(new ResourceEntry(groupKey, groupLanguages));
	}

	/// <summary>
	/// Chooses the group to write: the one the options name, otherwise, the first group of the tree, or group 1
	/// in a tree with none.
	/// </summary>
	/// <remarks>
	/// The directory lists named entries before numbered ones and the shell shows the first group, so a numbered
	/// group that is new can never become the application icon of a file whose first group is named. The named group
	/// is replaced instead and keeps its name.
	/// </remarks>
	private static ResourceKey ChooseGroup(ResourceDirectory groups, ExecutableIconOptions options)
	{
		bool namedFirst = groups.Entries.Count > 0 && groups.Entries[0].Key.IsNamed;

		if (options.GroupId is { } groupId)
		{
			var requested = ResourceKey.ForId(groupId);
			return namedFirst && groups.Find(requested) is null ? groups.Entries[0].Key : requested;
		}

		return groups.Entries.Count > 0 ? groups.Entries[0].Key : ResourceKey.ForId(1);
	}

	private static ResourceDirectory? FirstGroup(ResourceDirectory root)
	{
		ResourceDirectory? groups = root.FindDirectory(ResourceKey.ForId(GroupIconResourceType));
		return groups is { Entries.Count: > 0 } ? groups.Entries[0].Directory : null;
	}

	private static ResourceLeaf? FirstLeaf(ResourceDirectory? languages)
	{
		if (languages is null)
			return null;

		foreach (ResourceEntry entry in languages.Entries)
		{
			if (entry.Leaf is { } leaf)
				return leaf;
		}

		return null;
	}

	private static int? FirstLanguage(ResourceDirectory? languages)
	{
		if (languages is null)
			return null;

		foreach (ResourceEntry entry in languages.Entries)
		{
			if (entry.Leaf is not null)
				return entry.Key.Id;
		}

		return null;
	}

	/// <summary>Finds the first leaf of each numbered icon, with one pass over the icon directory.</summary>
	private static Dictionary<int, ResourceLeaf?> IndexIcons(ResourceDirectory? icons)
	{
		Dictionary<int, ResourceLeaf?> leaves = [];

		foreach (ResourceEntry entry in icons?.Entries ?? [])
		{
			if (!entry.Key.IsNamed)
				leaves.TryAdd(entry.Key.Id, FirstLeaf(entry.Directory));
		}

		return leaves;
	}

	/// <summary>
	/// Adds the icon ids that the group icons of a language directory list, reading each group icon once.
	/// </summary>
	/// <param name="ids">The set that receives the ids.</param>
	/// <param name="languages">The language directory of one group, or <see langword="null"/> for none.</param>
	/// <param name="readGroups">
	/// The group icon data that earlier calls with the same set have read, which this call skips and adds to.
	/// </param>
	private static void AddReferencedIconIds(HashSet<int> ids, ResourceDirectory? languages, HashSet<byte[]> readGroups)
	{
		if (languages is null)
			return;

		foreach (ResourceEntry entry in languages.Entries)
		{
			if (entry.Leaf is not { } leaf || leaf.Data.Length < GroupHeaderLength || !readGroups.Add(leaf.Data))
				continue;

			int count = Math.Min(
				BinaryPrimitives.ReadUInt16LittleEndian(leaf.Data.AsSpan(4)),
				(leaf.Data.Length - GroupHeaderLength) / GroupEntryLength
			);

			for (int i = 0; i < count; i++)
				ids.Add(BinaryPrimitives.ReadUInt16LittleEndian(leaf.Data.AsSpan(GroupHeaderLength + (i * GroupEntryLength) + 12)));
		}
	}
}
