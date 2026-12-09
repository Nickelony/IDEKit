using System.Buffers.Binary;
using System.Reflection.PortableExecutable;

namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// Reads and validates the headers of a PE image from a file or from memory, without holding the image.
/// </summary>
/// <remarks>
/// <para>
/// The reader copies the DOS header and the headers from the PE signature to the end of the section
/// table into one small array, and parses that array, so the memory it holds does not grow with the image.
/// The array puts the PE signature right behind the DOS header and clears the CLR header directory, so only its section
/// table and data directories describe the file; <see cref="PeImage.CheckSectionTable"/> receives the real offset
/// of the optional header.
/// </para>
/// <para>
/// The CLR header directory is cleared because <see cref="PEHeaders"/> reads that header from the section
/// data and checks the metadata against the whole image, which needs the bytes that a managed image keeps far
/// behind its headers. Reading resources needs neither.
/// </para>
/// </remarks>
internal static class PeHeaderReader
{
	private const int DosHeaderLength = 0x40;
	private const int PeOffsetField = 0x3C;

	private const int PrefixLength = 24;
	private const int SectionCountField = 6;
	private const int OptionalHeaderSizeField = 20;
	private const int ClrDirectoryIndex = 14;

	// A PE32+ optional header with all 16 data directories. The parser reads that much, and the section table behind it,
	// whatever size the file states.
	private const int MaxOptionalHeaderLength = 240;

	private const ushort Pe32Magic = 0x10B;
	private const ushort Pe32PlusMagic = 0x20B;

	/// <summary>Reads the headers of an image in memory.</summary>
	/// <returns>
	/// The headers, whose offsets are relative to the window and not to the image; see <see cref="PeHeaderSet"/>.
	/// </returns>
	/// <exception cref="InvalidDataException">The bytes are no PE image, or its headers lie outside it.</exception>
	internal static PeHeaderSet Read(ReadOnlySpan<byte> image)
	{
		int start = FindStart(image, image.Length);
		int length = MeasureHeaders(image.Slice(start, PrefixLength), available: image.Length - start);

		byte[] window = new byte[DosHeaderLength + length];

		image[..DosHeaderLength].CopyTo(window);
		image.Slice(start, length).CopyTo(window.AsSpan(DosHeaderLength));

		return Parse(window, start, image.Length);
	}

	/// <summary>Reads the headers of the file that a seekable stream holds.</summary>
	/// <returns>
	/// The headers, whose offsets are relative to the window and not to the file; see <see cref="PeHeaderSet"/>.
	/// </returns>
	/// <exception cref="InvalidDataException">
	/// The bytes are no PE image, or the file is shorter than its headers state.
	/// </exception>
	/// <exception cref="IOException">The stream cannot be read.</exception>
	internal static PeHeaderSet Read(Stream stream)
	{
		long fileLength = stream.Length;
		byte[] dos = new byte[Math.Min(DosHeaderLength, fileLength)];

		ReadAt(stream, 0, dos);

		int start = FindStart(dos, fileLength);
		Span<byte> prefix = stackalloc byte[PrefixLength];

		ReadAt(stream, start, prefix);

		int length = MeasureHeaders(prefix, available: fileLength - start);
		byte[] window = new byte[DosHeaderLength + length];

		dos.CopyTo(window, 0);
		ReadAt(stream, start, window.AsSpan(DosHeaderLength));

		return Parse(window, start, fileLength);
	}

	/// <summary>Fills a buffer from an offset of a seekable stream.</summary>
	/// <exception cref="InvalidDataException">The stream ends before the buffer is full.</exception>
	internal static void ReadAt(Stream stream, long offset, Span<byte> buffer)
	{
		stream.Position = offset;

		try
		{
			stream.ReadExactly(buffer);
		}
		catch (EndOfStreamException exception)
		{
			throw new InvalidDataException("The file is shorter than its headers state.", exception);
		}
	}

	private static int FindStart(ReadOnlySpan<byte> dosHeader, long fileLength)
	{
		if (dosHeader.Length < DosHeaderLength)
			throw new InvalidDataException("The file is no PE image.");

		int start = BinaryPrimitives.ReadInt32LittleEndian(dosHeader[PeOffsetField..]);

		return start < 0 || start > fileLength - PrefixLength ? throw new InvalidDataException("The file is no PE image.") : start;
	}

	// The headers end where the section table does, behind an optional header of the stated size or of the longest size, whichever
	// is greater, and a short file ends them where the file ends.
	private static int MeasureHeaders(ReadOnlySpan<byte> prefix, long available)
	{
		int sections = BinaryPrimitives.ReadUInt16LittleEndian(prefix[SectionCountField..]);
		int optionalHeader = BinaryPrimitives.ReadUInt16LittleEndian(prefix[OptionalHeaderSizeField..]);

		long tableEnd = PrefixLength + Math.Max(optionalHeader, MaxOptionalHeaderLength) + ((long)sections * PeImageOperations.SectionHeaderLength);

		return (int)Math.Min(tableEnd, available);
	}

	private static PeHeaderSet Parse(byte[] window, int start, long fileLength)
	{
		BinaryPrimitives.WriteInt32LittleEndian(window.AsSpan(PeOffsetField), DosHeaderLength);
		ClearClrDirectory(window);

		using var stream = new MemoryStream(window, writable: false);
		PeHeaderSet headers = PeImage.ParseHeaders(stream);

		PeImage.CheckSectionTable(headers.Headers, optionalHeaderOffset: (long)start + PrefixLength, fileLength);

		return headers;
	}

	private static void ClearClrDirectory(Span<byte> window)
	{
		int optionalHeader = DosHeaderLength + PrefixLength;

		if (window.Length < optionalHeader + 2)
			return;

		int tableOffset = BinaryPrimitives.ReadUInt16LittleEndian(window[optionalHeader..]) switch
		{
			Pe32Magic => 96,
			Pe32PlusMagic => 112,
			_ => -1,
		};

		if (tableOffset < 0)
			return;

		// The parser reads all 16 directories behind the optional header whatever size the file states, so the entry is cleared
		// wherever it lies in the window.
		int entry = optionalHeader + tableOffset + (ClrDirectoryIndex * 8);

		if (entry + 8 <= window.Length)
			window.Slice(entry, 8).Clear();
	}
}
