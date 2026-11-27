using System.Reflection.PortableExecutable;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers where the writer puts the new resource section of an executable whose layout has no room for it: full headers,
/// a section behind the resources, and a signature that the rewrite would invalidate.
/// </summary>
[TestClass]
public sealed class ExecutableIconWriterLayoutTests
{
	private static readonly int[] s_edges = [16, 32, 48, 256];

	public required TestContext TestContext { get; set; }

	private static IconImageSet SmallIcon() => new([PeImageTestHelpers.Square(16, 1), PeImageTestHelpers.Square(32, 2)]);

	/// <summary>The images of 16, 32, 48 and 256 pixels with an alpha channel, whose noise no compressor shrinks.</summary>
	private static IconImageSet AlphaIcon(params int[] edges)
	{
		var random = new Random(7);
		List<IconImage> images = [];

		foreach (int edge in edges.Length == 0 ? s_edges : edges)
		{
			byte[] pixels = new byte[edge * edge * 4];

			random.NextBytes(pixels);

			for (int i = 3; i < pixels.Length; i += 4)
				pixels[i] = (byte)(1 + (i / 4 % 255));

			var raster = new RasterImage(edge, edge, pixels);

			images.Add(edge < IconFileCodec.MaxImageSize ? IconImage.FromBitmap(raster) : IconImage.FromPng(raster));
		}

		return new IconImageSet(images);
	}

	private static byte[] Build(StubPeLayout layout) => PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(SmallIcon()), layout);

	private static void AssertReadsBack(byte[] changed, IconImageSet icon)
	{
		IconImageSet? read = ExecutableIconReader.Read(changed);

		Assert.IsNotNull(read);
		Assert.HasCount(icon.Count, read);

		foreach (IconImage image in icon)
		{
			IconImage found = read.FindBestFit(image.Width);

			Assert.AreEqual(image.Width, found.Width);
			Assert.AreSequenceEqual(image.Data.ToArray(), found.Data.ToArray());
		}

		RasterImage expected = icon.FindBestFit(48).Decode();
		RasterImage actual = read.FindBestFit(48).Decode();

		Assert.AreSequenceEqual(expected.Pixels.ToArray(), actual.Pixels.ToArray());

		ResourceDirectory tree = PeImage.Open(changed).ReadResources();
		ResourceEntry? version = tree.FindDirectory(ResourceKey.ForId(16))?.FindDirectory(ResourceKey.ForId(1))?.Find(ResourceKey.ForId(0x409));

		Assert.AreSequenceEqual(PeImageTestHelpers.VersionBytes, version!.Leaf!.Data);
	}

	/// <summary>Checks what a loader checks of the section table: ascending, gap-free addresses and data inside the file.</summary>
	private static void AssertSectionTable(byte[] changed)
	{
		PEHeaders headers = PeImageTestHelpers.Headers(changed);
		PEHeader peHeader = headers.PEHeader!;

		int expectedAddress = PeImageOperationsAlign(peHeader.SizeOfHeaders, peHeader.SectionAlignment);
		int rawEnd = peHeader.SizeOfHeaders;

		foreach (SectionHeader section in headers.SectionHeaders)
		{
			Assert.AreEqual(expectedAddress, section.VirtualAddress, $"The section {section.Name} leaves a gap or overlaps.");

			expectedAddress = PeImageOperationsAlign(section.VirtualAddress + Math.Max(section.VirtualSize, section.SizeOfRawData), peHeader.SectionAlignment);

			if (section.SizeOfRawData == 0)
				continue;

			Assert.AreEqual(0, section.PointerToRawData % peHeader.FileAlignment, $"The data of {section.Name} is not aligned.");
			Assert.IsGreaterThanOrEqualTo(rawEnd, section.PointerToRawData, $"The data of {section.Name} overlaps the one before it.");
			Assert.IsLessThanOrEqualTo(changed.Length, section.PointerToRawData + section.SizeOfRawData);

			rawEnd = section.PointerToRawData + section.SizeOfRawData;
		}

		Assert.AreEqual(expectedAddress, peHeader.SizeOfImage);
	}

	private static int PeImageOperationsAlign(int value, int alignment) => (value + alignment - 1) / alignment * alignment;

	/// <summary>Has the Windows loader read the group icon of the image as a data file and as an image, on Windows.</summary>
	private async Task AssertLoaderReadsAsync(byte[] image)
	{
		if (!OperatingSystem.IsWindows())
			return;

		using var folder = new TemporaryFolder("icons-layout-");
		string path = await WriteAsync(folder, image);

		Assert.IsGreaterThan(0, WindowsLoaderTestHelpers.LoadGroupIcon(path, groupId: 1));
	}

	private async Task<string> WriteAsync(TemporaryFolder folder, byte[] bytes, string name = "app.exe")
	{
		string path = folder.GetFilePath(name);

		await File.WriteAllBytesAsync(path, bytes, TestContext.CancellationToken);

		return path;
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task Replace_FullHeadersAndASectionBehindTheResources_GrowsTheHeadersAndMovesEveryOffset(bool pe32)
	{
		byte[] overlay = [9, 8, 7, 6];

		var layout = new StubPeLayout
		{
			Pe32 = pe32,
			FullHeaders = true,
			RelocVirtualAddress = StubPeLayout.DirectlyAfterResources,
			Checksum = true,
			Overlay = overlay,
		};

		byte[] image = Build(layout);
		IconImageSet icon = AlphaIcon();

		byte[] changed = ExecutableIconWriter.Replace(image, icon);

		PEHeaders before = PeImageTestHelpers.Headers(image);
		PEHeaders after = PeImageTestHelpers.Headers(changed);

		Assert.AreEqual(0x200, before.PEHeader!.SizeOfHeaders);
		Assert.AreEqual(0x400, after.PEHeader!.SizeOfHeaders);
		Assert.AreSequenceEqual([".text", ".gap", ".reloc", ".rsrc"], after.SectionHeaders.Select(section => section.Name).ToArray());
		Assert.AreEqual(before.SectionHeaders[0].VirtualAddress, after.SectionHeaders[0].VirtualAddress);
		Assert.AreEqual(before.SectionHeaders[2].VirtualAddress, after.SectionHeaders[2].VirtualAddress);
		Assert.AreEqual(before.PEHeader.AddressOfEntryPoint, after.PEHeader.AddressOfEntryPoint);
		Assert.AreEqual(before.SectionHeaders[0].PointerToRawData + 0x200, after.SectionHeaders[0].PointerToRawData);
		Assert.AreEqual(after.SectionHeaders[3].VirtualAddress, after.PEHeader.ResourceTableDirectory.RelativeVirtualAddress);

		Assert.AreSequenceEqual(
			PeImageTestHelpers.ReadSection(image, ".text"),
			PeImageTestHelpers.ReadSection(changed, ".text")
		);

		// The first 28 bytes of the section hold the debug entry, whose file offset moved with the data.
		Assert.AreSequenceEqual(
			PeImageTestHelpers.ReadSection(image, ".reloc")[28..],
			PeImageTestHelpers.ReadSection(changed, ".reloc")[28..]
		);

		Assert.IsTrue(after.TryGetDirectoryOffset(after.PEHeader.DebugTableDirectory, out int debugOffset));
		Assert.AreEqual(after.SectionHeaders[2].PointerToRawData, debugOffset);
		Assert.AreEqual(after.SectionHeaders[2].PointerToRawData + 28, BitConverter.ToInt32(changed, debugOffset + 24));

		Assert.AreEqual(changed.Length - overlay.Length, after.CoffHeader.PointerToSymbolTable);
		Assert.AreSequenceEqual(overlay, changed[after.CoffHeader.PointerToSymbolTable..]);
		Assert.AreEqual(PeImageTestHelpers.ComputeChecksum(changed), PeImageTestHelpers.StoredChecksum(changed));

		AssertSectionTable(changed);
		AssertReadsBack(changed, icon);

		await AssertLoaderReadsAsync(changed);
	}

	[TestMethod]
	public async Task Replace_FullHeadersOfAnExecutable_StillRunsAndHoldsTheNewIcon()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows runs a PE image.");

		var layout = new StubPeLayout { FullHeaders = true, RelocVirtualAddress = StubPeLayout.DirectlyAfterResources };

		byte[] image = Build(layout);

		using var folder = new TemporaryFolder("icons-layout-");
		string original = await WriteAsync(folder, image, "original.exe");

		Assert.AreEqual(0, await WindowsLoaderTestHelpers.RunAsync(original, TestContext.CancellationToken), "The test image does not run before the rewrite.");

		byte[] changed = ExecutableIconWriter.Replace(image, AlphaIcon());
		string copy = await WriteAsync(folder, changed, "copy.exe");

		Assert.AreEqual(0, await WindowsLoaderTestHelpers.RunAsync(copy, TestContext.CancellationToken));
	}

	[TestMethod]
	public void Replace_FullHeadersWithTheResourcesInTheLastSection_KeepsTheHeadersAndTheSectionCount()
	{
		byte[] image = Build(new StubPeLayout { FullHeaders = true });
		IconImageSet icon = AlphaIcon();

		byte[] changed = ExecutableIconWriter.Replace(image, icon);

		PEHeaders after = PeImageTestHelpers.Headers(changed);

		Assert.AreEqual(0x200, after.PEHeader!.SizeOfHeaders);
		Assert.HasCount(2, after.SectionHeaders);

		AssertSectionTable(changed);
		AssertReadsBack(changed, icon);
	}

	[TestMethod]
	public void Replace_FullHeadersWithRoomBehindTheResources_WritesTheSectionInPlace()
	{
		byte[] image = Build(new StubPeLayout { FullHeaders = true, RelocVirtualAddress = 0x2000 + 0x80000 });

		byte[] changed = ExecutableIconWriter.Replace(image, AlphaIcon());

		PEHeaders after = PeImageTestHelpers.Headers(changed);

		Assert.AreEqual(0x200, after.PEHeader!.SizeOfHeaders);
		Assert.HasCount(3, after.SectionHeaders);
		Assert.AreEqual(".rsrc", after.SectionHeaders[1].Name);
		Assert.AreEqual(0x2000, after.SectionHeaders[1].VirtualAddress);
	}

	[TestMethod]
	public async Task Replace_ASmallerResourceSectionBeforeAnotherSection_KeepsItsAddressRangeSoTheLoaderFindsNoGap()
	{
		byte[] image = PeImageTestHelpers.Build(
			PeImageTestHelpers.TreeWithIcon(AlphaIcon()),
			new StubPeLayout { RelocVirtualAddress = StubPeLayout.DirectlyAfterResources, Checksum = true }
		);

		AssertSectionTable(image);

		IconImageSet icon = AlphaIcon(16, 32, 48);
		byte[] changed = ExecutableIconWriter.Replace(image, icon);

		PEHeaders after = PeImageTestHelpers.Headers(changed);

		Assert.AreEqual(after.SectionHeaders[2].VirtualAddress, after.SectionHeaders[1].VirtualAddress + after.SectionHeaders[1].VirtualSize);
		Assert.IsLessThan(after.SectionHeaders[1].VirtualSize, after.PEHeader!.ResourceTableDirectory.Size);

		AssertSectionTable(changed);
		AssertReadsBack(changed, icon);

		await AssertLoaderReadsAsync(changed);
	}

	[TestMethod]
	public async Task Replace_AFlatImageWithTheRelocationsBehindTheResources_MovesTheRelocationSectionUp()
	{
		var layout = new StubPeLayout
		{
			Pe32 = true,
			Flat = true,
			BaseRelocations = true,
			Checksum = true,
			RelocVirtualAddress = StubPeLayout.DirectlyAfterResources,
		};

		byte[] image = Build(layout);

		using var folder = new TemporaryFolder("icons-layout-");

		if (!WindowsLoaderTestHelpers.LoadsAsDataFile(await WriteAsync(folder, image, "original.exe")) && OperatingSystem.IsWindows())
			Assert.Inconclusive("The loader refuses the flat test image before the rewrite.");

		IconImageSet icon = AlphaIcon();
		byte[] changed = ExecutableIconWriter.Replace(image, icon);

		PEHeaders before = PeImageTestHelpers.Headers(image);
		PEHeaders after = PeImageTestHelpers.Headers(changed);

		Assert.AreSequenceEqual([".text", ".rsrc", ".reloc"], after.SectionHeaders.Select(section => section.Name).ToArray());
		Assert.AreEqual(0x200, after.PEHeader!.SizeOfHeaders);
		Assert.AreEqual(before.SectionHeaders[1].VirtualAddress, after.SectionHeaders[1].VirtualAddress);
		Assert.IsGreaterThan(before.SectionHeaders[2].VirtualAddress, after.SectionHeaders[2].VirtualAddress);
		Assert.AreEqual(after.SectionHeaders[2].VirtualAddress, after.PEHeader.BaseRelocationTableDirectory.RelativeVirtualAddress);
		Assert.AreEqual(12, after.PEHeader.BaseRelocationTableDirectory.Size);

		foreach (SectionHeader section in after.SectionHeaders)
			Assert.AreEqual(section.PointerToRawData, section.VirtualAddress, $"The flat section {section.Name} no longer lies at its address.");

		byte[] relocations = PeImageTestHelpers.ReadSection(changed, ".reloc");

		Assert.AreSequenceEqual(PeImageTestHelpers.ReadSection(image, ".reloc"), relocations);
		Assert.AreEqual(PeImageTestHelpers.ComputeChecksum(changed), PeImageTestHelpers.StoredChecksum(changed));

		AssertSectionTable(changed);
		AssertReadsBack(changed, icon);

		await AssertLoaderReadsAsync(changed);
	}

	[TestMethod]
	public void Replace_AFlatImageWhereSomethingOtherThanTheRelocationsRefersToTheNextSection_NamesEveryBlockedPlacement()
	{
		byte[] image = Build(new StubPeLayout { Pe32 = true, Flat = true, RelocVirtualAddress = StubPeLayout.DirectlyAfterResources });

		var exception = Assert.Throws<NotSupportedException>(() => ExecutableIconWriter.Replace(image, AlphaIcon()));

		Assert.Contains("no room for another section header", exception.Message);
		Assert.Contains("aligned to 0x200", exception.Message);
		Assert.Contains("section .reloc follows the resources", exception.Message);
	}

	[TestMethod]
	public void Replace_FullHeadersWithTheFirstSectionRightBehindThem_NamesTheAddressThatBlocksTheGrowth()
	{
		byte[] image = Build(new StubPeLayout { FullHeaders = true, FirstSectionAddress = 0x200, RelocVirtualAddress = StubPeLayout.DirectlyAfterResources });

		var exception = Assert.Throws<NotSupportedException>(() => ExecutableIconWriter.Replace(image, AlphaIcon()));

		Assert.Contains("first section starts at 0x200", exception.Message);
	}

	[TestMethod]
	public void Replace_DataBehindTheSectionTable_IsNeverOverwrittenByANewSectionHeader()
	{
		byte[] image = Build(new StubPeLayout { RelocVirtualAddress = StubPeLayout.DirectlyAfterResources });

		PEHeaders headers = PeImageTestHelpers.Headers(image);
		int slot = headers.PEHeaderStartOffset + headers.CoffHeader.SizeOfOptionalHeader + (headers.SectionHeaders.Length * 40);

		image.AsSpan(slot, 40).Fill(0x5A);

		var exception = Assert.Throws<NotSupportedException>(() => ExecutableIconWriter.Replace(image, AlphaIcon()));

		Assert.Contains("holds data that a new section header would overwrite", exception.Message);
	}

	[TestMethod]
	public void Replace_ASignedExecutable_ThrowsAndNamesTheOption()
	{
		byte[] image = Build(new StubPeLayout { Certificate = new byte[16] });

		var exception = Assert.Throws<NotSupportedException>(() => ExecutableIconWriter.Replace(image, SmallIcon()));

		Assert.Contains("signed", exception.Message);
		Assert.Contains("RemoveSignature", exception.Message);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void Replace_ASignedExecutableWithRemoveSignature_CutsTheCertificateOffAndWritesTheIcon(bool fullHeaders)
	{
		byte[] certificate = Enumerable.Repeat((byte)0x77, 24).ToArray();

		var layout = new StubPeLayout
		{
			FullHeaders = fullHeaders,
			RelocVirtualAddress = StubPeLayout.DirectlyAfterResources,
			Overlay = [1, 2, 3, 4],
			Certificate = certificate,
			Checksum = true,
		};

		byte[] image = Build(layout);
		IconImageSet icon = AlphaIcon();

		byte[] changed = ExecutableIconWriter.Replace(image, icon, new ExecutableIconWriteOptions { RemoveSignature = true });

		PEHeaders after = PeImageTestHelpers.Headers(changed);

		Assert.AreEqual(0, after.PEHeader!.CertificateTableDirectory.Size);
		Assert.AreEqual(0, after.PEHeader.CertificateTableDirectory.RelativeVirtualAddress);
		Assert.IsFalse(changed.AsSpan().IndexOf(certificate) >= 0, "The certificate is still in the file.");
		Assert.AreSequenceEqual(new byte[] { 1, 2, 3, 4 }, changed[after.CoffHeader.PointerToSymbolTable..]);
		Assert.AreEqual(PeImageTestHelpers.ComputeChecksum(changed), PeImageTestHelpers.StoredChecksum(changed));

		AssertSectionTable(changed);
		AssertReadsBack(changed, icon);
	}

	[TestMethod]
	public void Replace_AnUnsignedExecutableWithRemoveSignature_WritesTheSameBytesAsTheDefault()
	{
		byte[] image = Build(new StubPeLayout { FullHeaders = true, RelocVirtualAddress = StubPeLayout.DirectlyAfterResources });
		IconImageSet icon = AlphaIcon();

		Assert.AreSequenceEqual(
			ExecutableIconWriter.Replace(image, icon),
			ExecutableIconWriter.Replace(image, icon, new ExecutableIconWriteOptions { RemoveSignature = true })
		);
	}

	// The payload of an installer, which no header points at and which the installer finds by its file offset.
	private static byte[] Payload() => [.. Enumerable.Range(0, 0x300).Select(i => (byte)(1 + (i % 251)))];

	[TestMethod]
	[DataRow(0)]
	[DataRow(StubPeLayout.DirectlyAfterResources)]
	public async Task Replace_APayloadBehindTheSectionsAndAnIconThatFits_KeepsThePayloadAtItsOffset(int relocAddress)
	{
		byte[] payload = Payload();
		var layout = new StubPeLayout { RelocVirtualAddress = relocAddress, Payload = payload, Checksum = true };

		// The old icon is the larger one, so the new icon fits in the raw size of the old resource section.
		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(AlphaIcon(16, 32, 48, 64)), layout);
		IconImageSet icon = AlphaIcon(16, 32);

		byte[] changed = ExecutableIconWriter.Replace(image, icon);

		Assert.HasCount(image.Length, changed, "The file keeps its length, so nothing behind the resources moves.");
		Assert.AreSequenceEqual(payload, changed[^payload.Length..]);
		Assert.AreEqual(PeImageTestHelpers.ComputeChecksum(changed), PeImageTestHelpers.StoredChecksum(changed));

		AssertSectionTable(changed);
		AssertReadsBack(changed, icon);
		await AssertLoaderReadsAsync(changed);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void Replace_APayloadBehindTheSectionsAndAnIconThatNeedsMoreRoom_RefusesTheExecutable(bool fullHeaders)
	{
		byte[] image = Build(new StubPeLayout { FullHeaders = fullHeaders, RelocVirtualAddress = StubPeLayout.DirectlyAfterResources, Payload = Payload() });

		var exception = Assert.Throws<NotSupportedException>(() => ExecutableIconWriter.Replace(image, AlphaIcon()));

		Assert.Contains("behind its sections", exception.Message);
	}

	[TestMethod]
	public void Replace_ZerosBehindTheSections_ArePaddingThatTheRewriteMayMove()
	{
		byte[] image = Build(new StubPeLayout { Payload = new byte[0x200] });
		IconImageSet icon = AlphaIcon();

		byte[] changed = ExecutableIconWriter.Replace(image, icon);

		AssertSectionTable(changed);
		AssertReadsBack(changed, icon);
	}
}
