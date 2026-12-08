using System.Buffers.Binary;
using System.Reflection.PortableExecutable;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>A PE image held in memory, with the readers of its headers and of its resource section.</summary>
/// <remarks>
/// <see cref="ResourceSectionWriter"/> writes the image with another resource tree. An image with a certificate table is no
/// input of that rewrite, because its digest covers what changes: <see cref="WithoutSignature"/> removes it first.
/// </remarks>
internal sealed class PeImage
{
	internal const int SecurityDirectoryIndex = 4;

	private PeImage(byte[] bytes, PEHeaders headers, PEHeader peHeader, int resourceSection)
	{
		Bytes = bytes;
		Headers = headers;
		PeHeader = peHeader;
		ResourceSection = resourceSection;
	}

	/// <summary>The bytes of the image, which no reader or writer changes.</summary>
	internal byte[] Bytes { get; }

	internal PEHeaders Headers { get; }

	internal PEHeader PeHeader { get; }

	/// <summary>The index of the section that holds the resource directory, or <c>-1</c> for an image without resources.</summary>
	internal int ResourceSection { get; }

	/// <summary>Whether the image carries a certificate table, which a rewrite invalidates.</summary>
	internal bool IsSigned => PeHeader.CertificateTableDirectory.Size != 0;

	/// <summary>The file offset of the optional header.</summary>
	internal int OptionalHeader => Headers.PEHeaderStartOffset;

	/// <summary>The file offset of the data directory table of the optional header.</summary>
	internal int DirectoryTable => OptionalHeader + (PeHeader.Magic == PEMagic.PE32Plus ? 112 : 96);

	/// <summary>The file offset of the section table.</summary>
	internal int SectionTable => OptionalHeader + Headers.CoffHeader.SizeOfOptionalHeader;

	/// <summary>Opens the image.</summary>
	/// <exception cref="InvalidDataException">
	/// The bytes are no PE image, or the resource directory points outside the file.
	/// </exception>
	internal static PeImage Open(byte[] bytes)
	{
		PEHeaders headers;

		try
		{
			using var stream = new MemoryStream(bytes, writable: false);
			headers = new PEHeaders(stream);
		}
		catch (Exception exception) when (exception is BadImageFormatException or IOException)
		{
			throw new InvalidDataException("The file is no PE image.", exception);
		}

		if (headers.PEHeader is null)
			throw new InvalidDataException("The file is a COFF object and has no PE header.");

		PEHeader peHeader = headers.PEHeader;

		// The section table follows the optional header, whose size the file states, so a forged size can send the table past the end of the file.
		if (
			(long)headers.PEHeaderStartOffset
				+ headers.CoffHeader.SizeOfOptionalHeader
				+ ((long)headers.SectionHeaders.Length * PeImageOperations.SectionHeaderLength)
			> bytes.Length
		)
		{
			throw new InvalidDataException("The section table lies outside the file.");
		}

		DirectoryEntry resources = peHeader.ResourceTableDirectory;
		int section = resources.Size == 0 ? -1 : headers.GetContainingSectionIndex(resources.RelativeVirtualAddress);

		return new PeImage(bytes, headers, peHeader, resourceSection: section);
	}

	/// <summary>Reads the resource tree.</summary>
	/// <param name="rootTypes">
	/// The numbers of the resource types to read, where the other types are skipped; empty reads every type.
	/// </param>
	/// <returns>The tree, which is empty when the image has no resources.</returns>
	internal ResourceDirectory ReadResources(ReadOnlySpan<int> rootTypes = default)
	{
		if (ResourceSection < 0)
			return new ResourceDirectory();

		SectionHeader section = Headers.SectionHeaders[ResourceSection];
		int start = section.PointerToRawData;

		if (start < 0 || start > Bytes.Length || section.SizeOfRawData < 0)
			throw new InvalidDataException("The resource section lies outside the file.");

		int length = Math.Min(section.SizeOfRawData, Bytes.Length - start);
		int treeOffset = PeHeader.ResourceTableDirectory.RelativeVirtualAddress - section.VirtualAddress;

		return ResourceDirectory.Parse(Bytes.AsSpan(start, length), sectionRva: (uint)section.VirtualAddress, treeOffset, rootTypes);
	}

	/// <summary>Writes the image without its certificate table.</summary>
	/// <returns>
	/// The bytes of the image with an empty security directory; the certificate is cut off when it ends the file,
	/// and the checksum is recomputed when the image had one.
	/// </returns>
	internal byte[] WithoutSignature()
	{
		DirectoryEntry certificate = PeHeader.CertificateTableDirectory;

		// The address field of the security directory is a file offset and not an address.
		long start = certificate.RelativeVirtualAddress;
		long end = start + certificate.Size;
		long sectionsEnd = 0;

		foreach (SectionHeader section in Headers.SectionHeaders)
		{
			if (section.SizeOfRawData > 0)
				sectionsEnd = Math.Max(sectionsEnd, (long)section.PointerToRawData + section.SizeOfRawData);
		}

		int length = start >= sectionsEnd && start <= Bytes.Length && end >= Bytes.Length ? (int)start : Bytes.Length;
		byte[] result = Bytes.AsSpan(0, length).ToArray();

		int entry = DirectoryTable + (SecurityDirectoryIndex * 8);

		if (ReadDirectoryCount() > SecurityDirectoryIndex && entry + 8 <= Math.Min(SectionTable, result.Length))
			result.AsSpan(entry, 8).Clear();

		PeImageOperations.RefreshChecksum(result, OptionalHeader, PeHeader.CheckSum);

		return result;
	}

	/// <summary>The number of data directories that the optional header states, at most 16.</summary>
	internal int ReadDirectoryCount()
	{
		int field = DirectoryTable - 4;

		return field < 0 || field + 4 > Bytes.Length ? 0 : (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(Bytes.AsSpan(field)), 16u);
	}

	/// <summary>The data directory at an index, or an empty one where the table holds none.</summary>
	internal DirectoryEntry ReadDirectory(int index)
	{
		int offset = DirectoryTable + (index * 8);

		return offset < 0 || offset + 8 > Math.Min(SectionTable, Bytes.Length)
			? default
			: new DirectoryEntry(
				BinaryPrimitives.ReadInt32LittleEndian(Bytes.AsSpan(offset)),
				BinaryPrimitives.ReadInt32LittleEndian(Bytes.AsSpan(offset + 4))
			);
	}
}
