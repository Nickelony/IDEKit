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
		using var stream = new MemoryStream(bytes, writable: false);
		PeHeaderSet set = ParseHeaders(stream);
		CheckSectionTable(set.Headers, set.Headers.PEHeaderStartOffset, bytes.Length);

		(PEHeaders headers, PEHeader peHeader) = set;

		return new PeImage(bytes, headers, peHeader, resourceSection: FindResourceSection(set));
	}

	/// <summary>Parses the headers that a stream holds, from the DOS header on.</summary>
	/// <exception cref="InvalidDataException">
	/// The bytes are no PE image, or they are a COFF object, which has no PE header.
	/// </exception>
	internal static PeHeaderSet ParseHeaders(Stream stream)
	{
		PEHeaders headers;

		try
		{
			headers = new PEHeaders(stream);
		}
		catch (Exception exception) when (exception is BadImageFormatException or IOException)
		{
			throw new InvalidDataException("The file is no PE image.", exception);
		}

		if (headers.PEHeader is not { } peHeader)
			throw new InvalidDataException("The file is a COFF object and has no PE header.");

		return new PeHeaderSet(headers, peHeader);
	}

	/// <summary>Checks that the section table lies inside the file.</summary>
	/// <param name="headers">The headers of the image.</param>
	/// <param name="optionalHeaderOffset">The offset of the optional header in the file.</param>
	/// <param name="fileLength">The length of the file.</param>
	/// <exception cref="InvalidDataException">The section table ends behind the file.</exception>
	/// <remarks>
	/// The section table follows the optional header, whose size the file states, so a forged size can send the table
	/// past the end of the file.
	/// </remarks>
	internal static void CheckSectionTable(PEHeaders headers, long optionalHeaderOffset, long fileLength)
	{
		long tableLength = (long)headers.SectionHeaders.Length * PeImageOperations.SectionHeaderLength;

		if (optionalHeaderOffset + headers.CoffHeader.SizeOfOptionalHeader + tableLength > fileLength)
			throw new InvalidDataException("The section table lies outside the file.");
	}

	/// <summary>Finds the section that holds the resource directory.</summary>
	/// <returns>The index of the section, or <c>-1</c> for an image without resources.</returns>
	internal static int FindResourceSection(PeHeaderSet headers)
	{
		DirectoryEntry resources = headers.Optional.ResourceTableDirectory;
		return resources.Size == 0 ? -1 : headers.Headers.GetContainingSectionIndex(resources.RelativeVirtualAddress);
	}

	/// <summary>Finds where the resource tree lies in the file.</summary>
	/// <param name="headers">The headers of the image.</param>
	/// <param name="section">The index of the section that holds the resource directory.</param>
	/// <param name="fileLength">The length of the file.</param>
	/// <exception cref="InvalidDataException">The raw data of the section lies outside the file.</exception>
	/// <remarks>
	/// A section whose raw data is declared past the end of the file keeps the bytes that the file has.
	/// </remarks>
	internal static ResourceSectionRange LocateResources(PeHeaderSet headers, int section, long fileLength)
	{
		SectionHeader header = headers.Headers.SectionHeaders[section];

		if (header.PointerToRawData < 0 || header.PointerToRawData > fileLength || header.SizeOfRawData < 0)
			throw new InvalidDataException("The resource section lies outside the file.");

		return new ResourceSectionRange(
			Start: header.PointerToRawData,
			Length: (int)Math.Min(header.SizeOfRawData, fileLength - header.PointerToRawData),
			Rva: (uint)header.VirtualAddress,
			TreeOffset: headers.Optional.ResourceTableDirectory.RelativeVirtualAddress - header.VirtualAddress
		);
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

		ResourceSectionRange range = LocateResources(new PeHeaderSet(Headers, PeHeader), ResourceSection, Bytes.Length);

		return ResourceDirectory.Parse(
			section: Bytes.AsSpan(range.Start, range.Length),
			sectionRva: range.Rva,
			treeOffset: range.TreeOffset,
			rootTypes
		);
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
