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

	internal const int FlatAlignment = 0x200;

	/// <summary>The address of the resource section in an image of the default layout.</summary>
	internal const int ResourceAddress = 0x2000;

	private const int DebugOffset = 0x100;

	/// <summary>Builds an image whose sections are .text, .rsrc and, after the resources, an optional .reloc.</summary>
	/// <remarks>
	/// The image runs: its entry point returns zero. The default layout leaves room in the headers for more section
	/// headers, and <see cref="StubPeLayout.FullHeaders"/> and <see cref="StubPeLayout.Flat"/> leave none.
	/// </remarks>
	internal static byte[] Build(ResourceDirectory? resources, StubPeLayout? layout = null) =>
		BuildImage(resources is null ? null : resources.Serialize, layout ?? new StubPeLayout());

	/// <summary>Builds an image whose resource section holds the given bytes as they are, which the section address names.</summary>
	internal static byte[] BuildWithSection(byte[] section, StubPeLayout? layout = null) => BuildImage(_ => section, layout ?? new StubPeLayout());

	private static byte[] BuildImage(Func<uint, byte[]>? sectionOf, StubPeLayout layout)
	{
		bool hasResources = sectionOf is not null;
		bool hasReloc = layout.RelocVirtualAddress != 0;
		int sectionCount = 1 + (hasResources ? 1 : 0) + (hasReloc ? 1 : 0);

		int optionalLength = layout.Pe32 ? 224 : 240;
		int sectionAlignment = layout.Flat ? FlatAlignment : SectionAlignment;
		int sizeOfHeaders = layout.FullHeaders || layout.Flat ? FlatAlignment : 0x400;
		int peOffset = layout.FullHeaders || layout.Flat ? sizeOfHeaders - (4 + 20 + optionalLength + (sectionCount * 40)) : 0x80;
		int sectionTable = peOffset + 4 + 20 + optionalLength;

		int textRaw = sizeOfHeaders;
		int textAddress = layout.Flat ? textRaw : layout.FirstSectionAddress;
		int rsrcStart = textRaw + 0x200;
		int rsrcAddress = layout.Flat ? rsrcStart : ResourceAddress;

		byte[] rsrc = sectionOf?.Invoke((uint)rsrcAddress) ?? [];
		int rsrcRaw = hasResources ? Align(rsrc.Length, FileAlignment) : 0;

		int relocStart = rsrcStart + rsrcRaw;
		int relocLength = hasReloc ? 0x200 : 0;
		int relocAddress = layout.RelocVirtualAddress == StubPeLayout.DirectlyAfterResources
			? (layout.Flat ? relocStart : rsrcAddress + Align(rsrc.Length, SectionAlignment))
			: layout.RelocVirtualAddress;

		int overlayStart = relocStart + relocLength;
		int payloadStart = overlayStart + (layout.Overlay?.Length ?? 0);
		int certificateStart = payloadStart + (layout.Payload?.Length ?? 0);
		int total = certificateStart + (layout.Certificate?.Length ?? 0);

		int imageEnd = hasReloc ? relocAddress + relocLength : hasResources ? rsrcAddress + rsrc.Length : rsrcAddress;

		byte[] bytes = new byte[total];
		Span<byte> span = bytes;

		span[0] = (byte)'M';
		span[1] = (byte)'Z';

		BinaryPrimitives.WriteInt32LittleEndian(span[0x3C..], peOffset);

		span[peOffset] = (byte)'P';
		span[peOffset + 1] = (byte)'E';

		Span<byte> coff = span[(peOffset + 4)..];

		BinaryPrimitives.WriteUInt16LittleEndian(coff, (ushort)(layout.Pe32 ? 0x14C : 0x8664));
		BinaryPrimitives.WriteUInt16LittleEndian(coff[2..], (ushort)sectionCount);
		BinaryPrimitives.WriteUInt16LittleEndian(coff[16..], (ushort)optionalLength);
		BinaryPrimitives.WriteUInt16LittleEndian(coff[18..], (ushort)(layout.Pe32 ? 0x102 : 0x22));

		if (layout.Overlay is not null)
			BinaryPrimitives.WriteInt32LittleEndian(coff[8..], overlayStart);

		Span<byte> optional = span[(peOffset + 24)..];

		BinaryPrimitives.WriteUInt16LittleEndian(optional, (ushort)(layout.Pe32 ? 0x10B : 0x20B));

		BinaryPrimitives.WriteUInt32LittleEndian(optional[4..], 0x200);
		BinaryPrimitives.WriteUInt32LittleEndian(optional[8..], (uint)(rsrcRaw + relocLength));
		BinaryPrimitives.WriteInt32LittleEndian(optional[16..], textAddress);
		BinaryPrimitives.WriteInt32LittleEndian(optional[20..], textAddress);

		if (layout.Pe32)
			BinaryPrimitives.WriteUInt32LittleEndian(optional[28..], 0x400000);
		else
			BinaryPrimitives.WriteUInt64LittleEndian(optional[24..], 0x140000000);

		BinaryPrimitives.WriteInt32LittleEndian(optional[32..], sectionAlignment);
		BinaryPrimitives.WriteInt32LittleEndian(optional[36..], FileAlignment);

		BinaryPrimitives.WriteUInt16LittleEndian(optional[40..], 6);
		BinaryPrimitives.WriteUInt16LittleEndian(optional[48..], 6);

		BinaryPrimitives.WriteInt32LittleEndian(optional[56..], Align(imageEnd, sectionAlignment));
		BinaryPrimitives.WriteInt32LittleEndian(optional[60..], sizeOfHeaders);

		BinaryPrimitives.WriteUInt16LittleEndian(optional[68..], 3);

		Span<byte> directories;

		if (layout.Pe32)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(optional[72..], 0x100000);
			BinaryPrimitives.WriteUInt32LittleEndian(optional[76..], 0x1000);
			BinaryPrimitives.WriteUInt32LittleEndian(optional[80..], 0x100000);
			BinaryPrimitives.WriteUInt32LittleEndian(optional[84..], 0x1000);
			BinaryPrimitives.WriteInt32LittleEndian(optional[92..], 16);
			directories = optional[96..];
		}
		else
		{
			BinaryPrimitives.WriteUInt64LittleEndian(optional[72..], 0x100000);
			BinaryPrimitives.WriteUInt64LittleEndian(optional[80..], 0x1000);
			BinaryPrimitives.WriteUInt64LittleEndian(optional[88..], 0x100000);
			BinaryPrimitives.WriteUInt64LittleEndian(optional[96..], 0x1000);
			BinaryPrimitives.WriteInt32LittleEndian(optional[108..], 16);
			directories = optional[112..];
		}

		if (hasResources)
		{
			BinaryPrimitives.WriteInt32LittleEndian(directories[16..], rsrcAddress);
			BinaryPrimitives.WriteInt32LittleEndian(directories[20..], rsrc.Length);
		}

		if (layout.Overlay is { } overlay)
			overlay.CopyTo(span[overlayStart..]);

		layout.Payload?.CopyTo(span[payloadStart..]);

		if (layout.Certificate is { } certificate)
		{
			certificate.CopyTo(span[certificateStart..]);

			BinaryPrimitives.WriteInt32LittleEndian(directories[32..], certificateStart);
			BinaryPrimitives.WriteInt32LittleEndian(directories[36..], certificate.Length);
		}

		int section = 0;

		WriteSection(
			span.Slice(sectionTable, sectionCount * 40),
			index: section++,
			name: ".text",
			virtualSize: 0x200,
			virtualAddress: textAddress,
			rawSize: 0x200,
			rawStart: textRaw,
			characteristics: 0x60000020
		);

		span.Slice(textRaw, 0x200).Fill(0xCC);

		// The entry point of the image: xor eax, eax and ret, which ends the process with exit code 0.
		span[textRaw] = 0x31;
		span[textRaw + 1] = 0xC0;
		span[textRaw + 2] = 0xC3;

		if (hasResources)
		{
			WriteSection(
				span.Slice(sectionTable, sectionCount * 40),
				index: section++,
				name: ".rsrc",
				virtualSize: rsrc.Length,
				virtualAddress: rsrcAddress,
				rawSize: rsrcRaw,
				rawStart: rsrcStart,
				characteristics: 0x40000040
			);

			rsrc.CopyTo(span[rsrcStart..]);
		}

		if (hasReloc)
		{
			WriteSection(
				span.Slice(sectionTable, sectionCount * 40),
				index: section,
				name: ".reloc",
				virtualSize: relocLength,
				virtualAddress: relocAddress,
				rawSize: relocLength,
				rawStart: relocStart,
				characteristics: 0x42000040
			);

			span.Slice(relocStart, relocLength).Fill(RelocFill);

			if (layout.BaseRelocations)
			{
				// One block for the page of the code, with two padding entries.
				BinaryPrimitives.WriteInt32LittleEndian(span[relocStart..], textAddress);
				BinaryPrimitives.WriteInt32LittleEndian(span[(relocStart + 4)..], 12);
				BinaryPrimitives.WriteInt32LittleEndian(span[(relocStart + 8)..], 0);

				BinaryPrimitives.WriteInt32LittleEndian(directories[40..], relocAddress);
				BinaryPrimitives.WriteInt32LittleEndian(directories[44..], 12);

				// The debug directory lies in the code section, where nothing moves it, and its data follows it.
				BinaryPrimitives.WriteInt32LittleEndian(directories[48..], textAddress + DebugOffset);
				BinaryPrimitives.WriteInt32LittleEndian(directories[52..], 28);

				Span<byte> debug = span[(textRaw + DebugOffset)..];

				BinaryPrimitives.WriteInt32LittleEndian(debug[20..], textAddress + DebugOffset + 28);
				BinaryPrimitives.WriteInt32LittleEndian(debug[24..], textRaw + DebugOffset + 28);
			}
			else
			{
				BinaryPrimitives.WriteInt32LittleEndian(directories[48..], relocAddress);
				BinaryPrimitives.WriteInt32LittleEndian(directories[52..], 28);

				Span<byte> debug = span[relocStart..];

				BinaryPrimitives.WriteInt32LittleEndian(debug[20..], relocAddress + 28);
				BinaryPrimitives.WriteInt32LittleEndian(debug[24..], relocStart + 28);
			}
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
		int checksumOffset = BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(0x3C)) + 24 + 64;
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

	internal static uint StoredChecksum(byte[] image) =>
		BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(0x3C)) + 24 + 64));

	/// <summary>
	/// Builds a resource tree with one icon group of the given images, and a version resource that a rewrite must keep.
	/// </summary>
	internal static ResourceDirectory TreeWithIcon(IconImageSet icon)
	{
		var tree = new ResourceDirectory();

		IconResources.Replace(tree, icon, ExecutableIconOptions.Default);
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

	private static void WriteSection(
		Span<byte> table,
		int index,
		string name,
		int virtualSize,
		int virtualAddress,
		int rawSize,
		int rawStart,
		uint characteristics
	)
	{
		Span<byte> entry = table.Slice(index * 40, 40);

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
