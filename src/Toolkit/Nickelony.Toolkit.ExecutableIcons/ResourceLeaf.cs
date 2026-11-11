namespace Nickelony.Toolkit.ExecutableIcons;

/// <summary>The payload of a resource and the code page it was written for.</summary>
internal sealed class ResourceLeaf(byte[] data, int codePage)
{
	internal byte[] Data { get; } = data;
	internal int CodePage { get; } = codePage;
}
