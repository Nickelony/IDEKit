namespace Nickelony.Toolkit.ExecutableIcons;

/// <summary>One entry of a resource directory: a sub-directory, or a payload at the last level.</summary>
internal sealed class ResourceEntry
{
	internal ResourceEntry(ResourceKey key, ResourceDirectory directory)
	{
		Key = key;
		Directory = directory;
	}

	internal ResourceEntry(ResourceKey key, ResourceLeaf leaf)
	{
		Key = key;
		Leaf = leaf;
	}

	internal ResourceKey Key { get; }

	internal ResourceDirectory? Directory { get; }

	internal ResourceLeaf? Leaf { get; }
}
