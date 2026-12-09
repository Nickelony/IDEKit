namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Reads the resource tree of a PE image that gives its application icon, from a file or from memory.
/// </summary>
/// <remarks>
/// A file is read for its headers and for the bytes of its resource section only, and an image in memory
/// is read in place, so no read copies the image. <see cref="PeImage"/> holds the whole image for the rewrites.
/// </remarks>
internal static class PeResourceReader
{
	/// <summary>The largest resource section that a read loads or parses, which is 256 MiB.</summary>
	internal const int MaxSectionLength = 256 * 1024 * 1024;

	/// <summary>Reads the resources of the application icon of the file at a path.</summary>
	/// <exception cref="InvalidDataException">
	/// The file is no PE image, or its headers or resources are malformed.
	/// </exception>
	/// <exception cref="IOException">The file cannot be read.</exception>
	internal static ResourceDirectory ReadIconTree(string path)
	{
		using var stream = new FileStream(
			path,
			mode: FileMode.Open,
			access: FileAccess.Read,
			share: FileShare.Read,
			bufferSize: 0,
			options: FileOptions.SequentialScan
		);

		if (!stream.CanSeek)
			throw new IOException($"The file at '{path}' cannot be read in parts.");

		PeHeaderSet headers = PeHeaderReader.Read(stream);
		int section = PeImage.FindResourceSection(headers);

		if (section < 0)
			return new ResourceDirectory();

		ResourceSectionRange range = PeImage.LocateResources(headers, section, stream.Length);
		CheckSectionSize(range);

		byte[] bytes = new byte[range.Length];
		PeHeaderReader.ReadAt(stream, range.Start, bytes);

		return ResourceDirectory.Parse(section: bytes, sectionRva: range.Rva, treeOffset: range.TreeOffset, rootTypes: IconResources.ReadTypes);
	}

	/// <summary>Reads the resources of the application icon of an image in memory.</summary>
	/// <exception cref="InvalidDataException">
	/// The bytes are no PE image, or its headers or resources are malformed.
	/// </exception>
	internal static ResourceDirectory ReadIconTree(ReadOnlySpan<byte> image)
	{
		PeHeaderSet headers = PeHeaderReader.Read(image);
		int section = PeImage.FindResourceSection(headers);

		if (section < 0)
			return new ResourceDirectory();

		ResourceSectionRange range = PeImage.LocateResources(headers, section, image.Length);

		CheckSectionSize(range);

		return ResourceDirectory.Parse(
			section: image.Slice(range.Start, range.Length),
			sectionRva: range.Rva,
			treeOffset: range.TreeOffset,
			rootTypes: IconResources.ReadTypes
		);
	}

	private static void CheckSectionSize(ResourceSectionRange range)
	{
		if (range.Length > MaxSectionLength)
			throw new InvalidDataException("The resource section is larger than the 256 MiB that the reader accepts.");
	}
}
