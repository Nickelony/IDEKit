using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Reflection.PortableExecutable;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Makes room for another section header by enlarging the header area of a PE image by whole file alignment blocks.
/// </summary>
/// <remarks>
/// <para>
/// The section table ends where the section data begins, so a table that fills its area leaves no slot for a section. The
/// header area is mapped as pages in front of the first section, and a linker rounds it up to the section
/// alignment, so there is usually room to enlarge it in the file without changing an address. The enlargement inserts
/// zero bytes behind the old header area and moves the data of every section back by their length, and every
/// file offset of the image moves with it.
/// </para>
/// <para>
/// The file offsets that the image carries are in the section table, in the pointer to the COFF symbol table, in the
/// debug directory entries and in the certificate table. The certificate table is the caller's to remove, because
/// its digest covers the offsets that change here. No address changes.
/// </para>
/// </remarks>
internal static class PeHeaderExpander
{
	/// <summary>Enlarges the header area so that the section table has room for one more section header.</summary>
	/// <param name="bytes">The bytes of the image.</param>
	/// <param name="headers">The headers of the image.</param>
	/// <param name="peHeader">The optional header of the image.</param>
	/// <param name="grown">The bytes of the enlarged image, or <see langword="null"/> when a constraint blocks it.</param>
	/// <param name="problem">The constraint that blocks the enlargement, or <see langword="null"/> when it succeeds.</param>
	/// <returns><see langword="true"/> when the header area grew.</returns>
	internal static bool TryGrow(byte[] bytes, PEHeaders headers, PEHeader peHeader, [NotNullWhen(true)] out byte[]? grown, out string? problem)
	{
		grown = null;

		int count = headers.SectionHeaders.Length;
		int sectionTable = headers.PEHeaderStartOffset + headers.CoffHeader.SizeOfOptionalHeader;
		int oldSize = peHeader.SizeOfHeaders;
		int fileAlignment = peHeader.FileAlignment;

		long tableEnd = sectionTable + ((long)(count + 1) * PeImageOperations.SectionHeaderLength);

		problem = Check(bytes, headers, peHeader, tableEnd);

		if (problem is not null)
			return false;

		int newSize = PeImageOperations.Align((int)tableEnd, fileAlignment);
		int added = newSize - oldSize;

		byte[] result = new byte[bytes.Length + added];

		bytes.AsSpan(0, oldSize).CopyTo(result);
		bytes.AsSpan(oldSize).CopyTo(result.AsSpan(newSize));

		Func<int, int> map = offset => offset >= oldSize ? offset + added : offset;

		for (int i = 0; i < count; i++)
		{
			Span<byte> entry = result.AsSpan(sectionTable + (i * PeImageOperations.SectionHeaderLength), PeImageOperations.SectionHeaderLength);

			PeImageOperations.MapField(entry[20..], map);
			PeImageOperations.MapField(entry[24..], map);
			PeImageOperations.MapField(entry[28..], map);
		}

		PeImageOperations.MapField(result.AsSpan(headers.CoffHeaderStartOffset + 8), map);
		BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(headers.PEHeaderStartOffset + 60), newSize);
		PeImageOperations.MapDebugEntries(result, headers, peHeader.DebugTableDirectory, map);

		grown = result;

		return true;
	}

	private static string? Check(byte[] bytes, PEHeaders headers, PEHeader peHeader, long tableEnd)
	{
		int oldSize = peHeader.SizeOfHeaders;
		int fileAlignment = peHeader.FileAlignment;
		int sectionAlignment = peHeader.SectionAlignment;

		if (sectionAlignment < PeImageOperations.PageSize)
			return $"The sections are aligned to 0x{sectionAlignment:X}, below a page, so the file offset of each equals its address and cannot move.";

		if (fileAlignment == 0 || oldSize <= 0 || oldSize % fileAlignment != 0 || oldSize > bytes.Length)
			return "The header area is no multiple of the file alignment, or it passes the end of the file.";

		if (tableEnd + fileAlignment > int.MaxValue || (long)bytes.Length + fileAlignment > int.MaxValue)
			return "The file is too large to grow.";

		int newSize = PeImageOperations.Align((int)tableEnd, fileAlignment);

		if (newSize <= oldSize)
			return "The area behind the section table holds data that a new section header would overwrite.";

		int firstAddress = int.MaxValue;

		foreach (SectionHeader section in headers.SectionHeaders)
		{
			firstAddress = Math.Min(firstAddress, section.VirtualAddress);

			if (section.SizeOfRawData > 0 && section.PointerToRawData < oldSize)
				return $"The data of the section {section.Name} lies inside the header area.";
		}

		if (PeImageOperations.Align(newSize, sectionAlignment) > firstAddress)
			return $"The first section starts at 0x{firstAddress:X}, so the header area cannot grow to 0x{newSize:X} without reaching it.";

		int tableStart = headers.PEHeaderStartOffset + headers.CoffHeader.SizeOfOptionalHeader + (headers.SectionHeaders.Length * PeImageOperations.SectionHeaderLength);
		int occupiedEnd = (int)Math.Min(tableEnd, oldSize);

		if (occupiedEnd > tableStart && bytes.AsSpan(tableStart, occupiedEnd - tableStart).ContainsAnyExcept((byte)0))
			return "The area behind the section table holds data that a new section header would overwrite.";

		return null;
	}
}
