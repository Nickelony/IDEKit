using System.Buffers.Binary;

namespace Nickelony.Toolkit.Icons;

/// <summary>Reads and replaces the application icon in the resource tree of a PE image.</summary>
/// <remarks>
/// The application icon is the first group icon of the tree, which is the one the shell shows for the file. A group lists the images of the icon,
/// and each image is a separate icon resource that the group names by number.
/// </remarks>
internal static class IconResources
{
	private const int IconResourceType = 3;
	private const int GroupIconResourceType = 14;
	private const int GroupHeaderLength = 6;
	private const int GroupEntryLength = 14;
	private const int NeutralLanguage = 0;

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

		ResourceDirectory? icons = root.FindDirectory(ResourceKey.ForId(IconResourceType));
		var images = new List<IconImage>(count);

		for (int i = 0; i < count; i++)
		{
			ReadOnlySpan<byte> entry = data.AsSpan(GroupHeaderLength + (i * GroupEntryLength), GroupEntryLength);
			int iconId = BinaryPrimitives.ReadUInt16LittleEndian(entry[12..]);

			if (icons?.FindDirectory(ResourceKey.ForId(iconId)) is not { } languages || FirstLeaf(languages) is not { } iconLeaf)
				continue;

			images.Add(IconImageFactory.Create(widthByte: entry[0], heightByte: entry[1], bitCount: BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]), data: iconLeaf.Data));
		}

		return images.Count == 0 ? null : new IconImageSet(images);
	}

	/// <summary>Replaces the images of the first group icon, or adds a group icon when the tree has none.</summary>
	internal static void Replace(ResourceDirectory root, IconImageSet images)
	{
		IconFileCodec.EnsureFits(images);

		ResourceDirectory icons = root.GetOrAddDirectory(ResourceKey.ForId(IconResourceType));
		ResourceDirectory groups = root.GetOrAddDirectory(ResourceKey.ForId(GroupIconResourceType));

		ResourceKey groupKey = groups.Entries.Count > 0 ? groups.Entries[0].Key : ResourceKey.ForId(1);
		int language = FirstLanguage(groups.FindDirectory(groupKey)) ?? NeutralLanguage;

		HashSet<int> replacedIds = ReferencedIconIds(groups.FindDirectory(groupKey));

		foreach (ResourceEntry other in groups.Entries)
		{
			if (other.Key != groupKey)
				replacedIds.ExceptWith(ReferencedIconIds(other.Directory));
		}

		foreach (int id in replacedIds)
			icons.Remove(ResourceKey.ForId(id));

		byte[] group = new byte[GroupHeaderLength + (images.Count * GroupEntryLength)];

		BinaryPrimitives.WriteUInt16LittleEndian(group.AsSpan(2), 1);
		BinaryPrimitives.WriteUInt16LittleEndian(group.AsSpan(4), (ushort)images.Count);

		int nextId = 0;

		for (int i = 0; i < images.Count; i++)
		{
			IconImage image = images[i];

			do
				nextId++;
			while (icons.Find(ResourceKey.ForId(nextId)) is not null);

			var languages = new ResourceDirectory();

			languages.Replace(new ResourceEntry(ResourceKey.ForId(language), new ResourceLeaf(image.Data.ToArray(), 0)));
			icons.Replace(new ResourceEntry(ResourceKey.ForId(nextId), languages));

			Span<byte> entry = group.AsSpan(GroupHeaderLength + (i * GroupEntryLength), GroupEntryLength);

			entry[0] = (byte)(image.Width == IconFileCodec.MaxImageSize ? 0 : image.Width);
			entry[1] = (byte)(image.Height == IconFileCodec.MaxImageSize ? 0 : image.Height);

			BinaryPrimitives.WriteUInt16LittleEndian(entry[4..], 1);
			BinaryPrimitives.WriteUInt16LittleEndian(entry[6..], (ushort)image.BitsPerPixel);

			BinaryPrimitives.WriteUInt32LittleEndian(entry[8..], (uint)image.Data.Length);
			BinaryPrimitives.WriteUInt16LittleEndian(entry[12..], (ushort)nextId);
		}

		var groupLanguages = new ResourceDirectory();

		groupLanguages.Replace(new ResourceEntry(ResourceKey.ForId(language), new ResourceLeaf(group, 0)));
		groups.Replace(new ResourceEntry(groupKey, groupLanguages));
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

	private static HashSet<int> ReferencedIconIds(ResourceDirectory? languages)
	{
		var ids = new HashSet<int>();

		if (languages is null)
			return ids;

		foreach (ResourceEntry entry in languages.Entries)
		{
			if (entry.Leaf is not { } leaf || leaf.Data.Length < GroupHeaderLength)
				continue;

			int count = Math.Min(BinaryPrimitives.ReadUInt16LittleEndian(leaf.Data.AsSpan(4)), (leaf.Data.Length - GroupHeaderLength) / GroupEntryLength);

			for (int i = 0; i < count; i++)
				ids.Add(BinaryPrimitives.ReadUInt16LittleEndian(leaf.Data.AsSpan(GroupHeaderLength + (i * GroupEntryLength) + 12)));
		}

		return ids;
	}
}
