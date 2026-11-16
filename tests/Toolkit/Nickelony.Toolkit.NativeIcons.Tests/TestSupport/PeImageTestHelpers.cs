using System.Buffers.Binary;
using System.Reflection.PortableExecutable;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Builds small PE32+ images with a known layout and reads their parts back, so a rewrite can be checked byte by byte.
/// </summary>
internal static class PeImageTestHelpers
{
	internal const int SectionAlignment = 0x1000;
	internal const int FileAlignment = 0x200;

	internal const byte RelocFill = 0xAB;

	private const int PeOffset = 0x80;
	private const int OptionalHeaderLength = 240;
	private const int SectionTable = PeOffset + 4 + 20 + OptionalHeaderLength;

	/// <summary>Builds an image whose sections are .text, .rsrc and, after the resources, an optional .reloc.</summary>
	internal static byte[] Build(ResourceDirectory? resources, StubPeLayout? layout = null)
	{
		layout ??= new StubPeLayout();

		byte[] rsrc = resources?.Serialize(0x2000) ?? [];
		bool hasResources = resources is not null;

		int rsrcRaw = hasResources ? Align(rsrc.Length, FileAlignment) : 0;
		int sectionCount = 1 + (hasResources ? 1 : 0) + (layout.RelocVirtualAddress > 0 ? 1 : 0);

		int textRaw = 0x400;
		int rsrcStart = textRaw + 0x200;
		int relocStart = rsrcStart + rsrcRaw;
		int relocLength = layout.RelocVirtualAddress > 0 ? 0x200 : 0;
		int total = relocStart + relocLength + (layout.Overlay?.Length ?? 0);

		byte[] bytes = new byte[total];
		Span<byte> span = bytes;

		span[0] = (byte)'M';
		span[1] = (byte)'Z';

		BinaryPrimitives.WriteInt32LittleEndian(span[0x3C..], PeOffset);

		span[PeOffset] = (byte)'P';
		span[PeOffset + 1] = (byte)'E';

		Span<byte> coff = span[(PeOffset + 4)..];

		BinaryPrimitives.WriteUInt16LittleEndian(coff, 0x8664);
		BinaryPrimitives.WriteUInt16LittleEndian(coff[2..], (ushort)sectionCount);
		BinaryPrimitives.WriteUInt16LittleEndian(coff[16..], OptionalHeaderLength);
		BinaryPrimitives.WriteUInt16LittleEndian(coff[18..], 0x22);

		Span<byte> optional = span[(PeOffset + 24)..];
		BinaryPrimitives.WriteUInt16LittleEndian(optional, 0x20B);

		BinaryPrimitives.WriteUInt32LittleEndian(optional[4..], 0x200);
		BinaryPrimitives.WriteUInt32LittleEndian(optional[8..], (uint)(rsrcRaw + relocLength));
		BinaryPrimitives.WriteUInt32LittleEndian(optional[16..], 0x1000);
		BinaryPrimitives.WriteUInt32LittleEndian(optional[20..], 0x1000);

		BinaryPrimitives.WriteUInt64LittleEndian(optional[24..], 0x140000000);

		BinaryPrimitives.WriteInt32LittleEndian(optional[32..], SectionAlignment);
		BinaryPrimitives.WriteInt32LittleEndian(optional[36..], FileAlignment);

		BinaryPrimitives.WriteUInt16LittleEndian(optional[40..], 6);
		BinaryPrimitives.WriteUInt16LittleEndian(optional[48..], 6);

		BinaryPrimitives.WriteInt32LittleEndian(optional[56..], Align(ImageEnd(layout, rsrc.Length, hasResources), SectionAlignment));
		BinaryPrimitives.WriteInt32LittleEndian(optional[60..], 0x400);

		BinaryPrimitives.WriteUInt16LittleEndian(optional[68..], 3);
		BinaryPrimitives.WriteInt32LittleEndian(optional[108..], 16);

		Span<byte> directories = optional[112..];

		if (hasResources)
		{
			BinaryPrimitives.WriteInt32LittleEndian(directories[16..], 0x2000);
			BinaryPrimitives.WriteInt32LittleEndian(directories[20..], rsrc.Length);
		}

		if (layout.Overlay is { } overlay)
		{
			overlay.CopyTo(span[(relocStart + relocLength)..]);

			BinaryPrimitives.WriteInt32LittleEndian(directories[32..], relocStart + relocLength);
			BinaryPrimitives.WriteInt32LittleEndian(directories[36..], overlay.Length);
		}

		int section = 0;

		WriteSection(
			span,
			index: section++,
			name: ".text",
			virtualSize: 0x200,
			virtualAddress: 0x1000,
			rawSize: 0x200,
			rawStart: textRaw,
			characteristics: 0x60000020
		);

		span.Slice(textRaw, 0x200).Fill(0xCC);

		if (hasResources)
		{
			WriteSection(
				span,
				index: section++,
				name: ".rsrc",
				virtualSize: rsrc.Length,
				virtualAddress: 0x2000,
				rawSize: rsrcRaw,
				rawStart: rsrcStart,
				characteristics: 0x40000040
			);

			rsrc.CopyTo(span[rsrcStart..]);
		}

		if (layout.RelocVirtualAddress > 0)
		{
			WriteSection(
				span,
				index: section,
				name: ".reloc",
				virtualSize: relocLength,
				virtualAddress: layout.RelocVirtualAddress,
				rawSize: relocLength,
				rawStart: relocStart,
				characteristics: 0x42000040
			);

			span.Slice(relocStart, relocLength).Fill(RelocFill);

			BinaryPrimitives.WriteInt32LittleEndian(directories[48..], layout.RelocVirtualAddress);
			BinaryPrimitives.WriteInt32LittleEndian(directories[52..], 28);

			Span<byte> debug = span[relocStart..];

			BinaryPrimitives.WriteInt32LittleEndian(debug[20..], layout.RelocVirtualAddress + 28);
			BinaryPrimitives.WriteInt32LittleEndian(debug[24..], relocStart + 28);
		}

		if (layout.Checksum)
			BinaryPrimitives.WriteUInt32LittleEndian(optional[64..], ComputeChecksum(bytes));

		return bytes;
	}

	/// <summary>Reads the bytes of a named section out of a built image.</summary>
	internal static byte[] ReadSection(byte[] image, string name)
	{
		PEHeaders headers = Headers(image);

		foreach (SectionHeader section in headers.SectionHeaders)
		{
			if (section.Name == name)
				return image.AsSpan(section.PointerToRawData, section.SizeOfRawData).ToArray();
		}

		throw new InvalidOperationException($"The image has no {name} section.");
	}

	internal static PEHeaders Headers(byte[] image)
	{
		using var stream = new MemoryStream(image);
		return new PEHeaders(stream);
	}

	/// <summary>Computes the PE checksum with the 32-bit carry algorithm of the Windows loader.</summary>
	internal static uint ComputeChecksum(byte[] image)
	{
		int checksumOffset = PeOffset + 24 + 64;
		uint sum = 0;

		for (int i = 0; i < image.Length; i += 2)
		{
			uint word =
				i == checksumOffset || i == checksumOffset + 2 ? 0
				: i + 1 < image.Length ? (uint)BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(i))
				: image[i];

			sum += word;
			sum = (sum & 0xFFFF) + (sum >> 16);
		}

		sum = (sum & 0xFFFF) + (sum >> 16);

		return (uint)(ushort)sum + (uint)image.Length;
	}

	internal static uint StoredChecksum(byte[] image) => BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(PeOffset + 24 + 64));

	/// <summary>
	/// Builds a resource tree with one icon group of the given images, and a version resource that a rewrite must keep.
	/// </summary>
	internal static ResourceDirectory TreeWithIcon(IconImageSet icon)
	{
		var tree = new ResourceDirectory();

		IconResources.Replace(tree, icon, ExecutableIconWriteOptions.Default);
		tree.GetOrAddDirectory(ResourceKey.ForId(16)).Replace(new ResourceEntry(ResourceKey.ForId(1), VersionLanguages()));

		return tree;
	}

	/// <summary>
	/// Lists, for each group icon of the image, the id of its language and the ids of the icon resources
	/// its directory names.
	/// </summary>
	internal static SortedDictionary<int, (int Language, int[] ImageIds)> Groups(byte[] image)
	{
		SortedDictionary<int, (int Language, int[] ImageIds)> groups = [];

		ResourceDirectory? directory = PeImage.Open(image).ReadResources().FindDirectory(ResourceKey.ForId(14));

		foreach (ResourceEntry group in directory?.Entries ?? [])
		{
			ResourceEntry language = group.Directory!.Entries[0];
			byte[] data = language.Leaf!.Data;
			int count = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4));

			groups[group.Key.Id] = (
				language.Key.Id,
				[.. Enumerable.Range(0, count).Select(i => (int)BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6 + (i * 14) + 12)))]
			);
		}

		return groups;
	}

	/// <summary>Lists the ids of the icon resources of the image.</summary>
	internal static int[] IconIds(byte[] image) =>
		[.. PeImage.Open(image).ReadResources().FindDirectory(ResourceKey.ForId(3))?.Entries.Select(entry => entry.Key.Id) ?? []];

	internal static IconImage Square(int size, byte fill, int bitsPerPixel = 32) =>
		new(width: size, height: size, bitsPerPixel, data: Enumerable.Repeat(fill, 40 + (size * 4)).ToArray());

	internal static readonly byte[] VersionBytes = [1, 2, 3, 4, 5];

	private static ResourceDirectory VersionLanguages()
	{
		var languages = new ResourceDirectory();

		languages.Replace(new ResourceEntry(ResourceKey.ForId(0x409), new ResourceLeaf(VersionBytes, 1252)));

		return languages;
	}

	private static int ImageEnd(StubPeLayout layout, int rsrcLength, bool hasResources)
	{
		if (layout.RelocVirtualAddress > 0)
			return layout.RelocVirtualAddress + 0x200;

		return hasResources ? 0x2000 + rsrcLength : 0x2000;
	}

	private static void WriteSection(
		Span<byte> span,
		int index,
		string name,
		int virtualSize,
		int virtualAddress,
		int rawSize,
		int rawStart,
		uint characteristics
	)
	{
		Span<byte> entry = span.Slice(SectionTable + (index * 40), 40);

		for (int i = 0; i < name.Length; i++)
			entry[i] = (byte)name[i];

		BinaryPrimitives.WriteInt32LittleEndian(entry[8..], virtualSize);
		BinaryPrimitives.WriteInt32LittleEndian(entry[12..], virtualAddress);
		BinaryPrimitives.WriteInt32LittleEndian(entry[16..], rawSize);
		BinaryPrimitives.WriteInt32LittleEndian(entry[20..], rawStart);

		BinaryPrimitives.WriteUInt32LittleEndian(entry[36..], characteristics);
	}

	private static int Align(int value, int alignment) => (value + alignment - 1) / alignment * alignment;
}
