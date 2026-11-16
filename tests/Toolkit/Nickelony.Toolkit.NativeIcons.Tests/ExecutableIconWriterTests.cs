using System.Reflection.PortableExecutable;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the rewrite of the resource section: the new icon, the resources that stay, and what moves in the file.
/// </summary>
[TestClass]
public sealed class ExecutableIconWriterTests
{
	public required TestContext TestContext { get; set; }

	private static IconImageSet Icon(params IconImage[] images) => new(images);

	private static IconImageSet SmallIcon() => Icon(PeImageTestHelpers.Square(16, 1), PeImageTestHelpers.Square(32, 2));

	[TestMethod]
	public void Replace_ResourcesInTheLastSection_ReadsBackTheNewIconAndKeepsTheVersion()
	{
		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(SmallIcon()));
		IconImageSet icon = Icon(PeImageTestHelpers.Square(48, 7), PeImageTestHelpers.Square(256, 9));

		byte[] changed = ExecutableIconWriter.Replace(image, icon);

		IconImageSet? read = ExecutableIconReader.Read(changed);

		Assert.IsNotNull(read);
		Assert.HasCount(2, read);
		Assert.AreEqual(48, read[0].Width);
		Assert.AreEqual(256, read[1].Width);
		Assert.AreSequenceEqual(icon[1].Data.ToArray(), read[1].Data.ToArray());

		ResourceDirectory tree = PeImage.Open(changed).ReadResources();
		ResourceEntry? version = tree.FindDirectory(ResourceKey.ForId(16))?.FindDirectory(ResourceKey.ForId(1))?.Find(ResourceKey.ForId(0x409));

		Assert.AreSequenceEqual(PeImageTestHelpers.VersionBytes, version!.Leaf!.Data);
		Assert.AreEqual(1252, version.Leaf.CodePage);
	}

	[TestMethod]
	public void Replace_AGrowingLastSection_GrowsTheImageAndTheFile()
	{
		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(SmallIcon()));
		IconImageSet icon = Icon(new IconImage(width: 256, height: 256, bitsPerPixel: 32, data: new byte[0x3000]));

		byte[] changed = ExecutableIconWriter.Replace(image, icon);

		PEHeaders headers = PeImageTestHelpers.Headers(changed);
		SectionHeader rsrc = headers.SectionHeaders[1];

		Assert.IsGreaterThan(image.Length, changed.Length);
		Assert.AreEqual(0, rsrc.SizeOfRawData % PeImageTestHelpers.FileAlignment);
		Assert.AreEqual(changed.Length, rsrc.PointerToRawData + rsrc.SizeOfRawData);
		Assert.IsGreaterThanOrEqualTo(rsrc.VirtualAddress + rsrc.VirtualSize, headers.PEHeader!.SizeOfImage);
		Assert.AreEqual(rsrc.VirtualSize, headers.PEHeader.ResourceTableDirectory.Size);
	}

	[TestMethod]
	public void Replace_ASectionAfterTheResources_KeepsItsAddressAndMovesItsBytesAndPointers()
	{
		var layout = new StubPeLayout { RelocVirtualAddress = 0x4000 };

		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(SmallIcon()), layout);
		IconImageSet icon = Icon(new IconImage(width: 256, height: 256, bitsPerPixel: 32, data: new byte[0x1800]));

		byte[] changed = ExecutableIconWriter.Replace(image, icon);

		PEHeaders before = PeImageTestHelpers.Headers(image);
		PEHeaders after = PeImageTestHelpers.Headers(changed);

		SectionHeader reloc = after.SectionHeaders[2];

		Assert.AreEqual(before.SectionHeaders[2].VirtualAddress, reloc.VirtualAddress);
		Assert.AreEqual(before.PEHeader!.SizeOfImage, after.PEHeader!.SizeOfImage);
		Assert.AreNotEqual(before.SectionHeaders[2].PointerToRawData, reloc.PointerToRawData);

		byte[] relocBytes = PeImageTestHelpers.ReadSection(changed, ".reloc");
		Assert.IsTrue(relocBytes.AsSpan(28).ToArray().All(value => value == PeImageTestHelpers.RelocFill));

		Assert.IsTrue(after.TryGetDirectoryOffset(after.PEHeader.DebugTableDirectory, out int debugOffset));
		Assert.AreEqual(reloc.PointerToRawData, debugOffset);
		Assert.AreEqual(reloc.PointerToRawData + 28, BitConverter.ToInt32(changed, debugOffset + 24));
		Assert.IsNotNull(ExecutableIconReader.Read(changed));
	}

	[TestMethod]
	public void Replace_AnOverlayAfterTheLastSection_MovesTheSecurityDirectoryWithIt()
	{
		byte[] overlay = [9, 8, 7, 6];
		var layout = new StubPeLayout { RelocVirtualAddress = 0x4000, Overlay = overlay };
		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(SmallIcon()), layout);

		byte[] changed = ExecutableIconWriter.Replace(image, Icon(new IconImage(width: 256, height: 256, bitsPerPixel: 32, data: new byte[0x1800])));

		PEHeaders headers = PeImageTestHelpers.Headers(changed);
		int offset = headers.PEHeader!.CertificateTableDirectory.RelativeVirtualAddress;

		Assert.AreEqual(changed.Length - overlay.Length, offset);
		Assert.AreSequenceEqual(overlay, changed[offset..]);
	}

	[TestMethod]
	public void Replace_ANewSectionThatReachesTheNextOne_MovesItBehindTheLastSectionAndKeepsTheOthersInPlace()
	{
		var layout = new StubPeLayout
		{
			RelocVirtualAddress = 0x3000,
			Checksum = true,
			Overlay = [9, 8, 7, 6],
		};

		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(SmallIcon()), layout);

		byte[] changed = ExecutableIconWriter.Replace(image, Icon(new IconImage(width: 256, height: 256, bitsPerPixel: 32, data: new byte[0x1800])));

		PEHeaders headers = PeImageTestHelpers.Headers(changed);

		Assert.AreEqual(".text", headers.SectionHeaders[0].Name);
		Assert.AreEqual(".gap", headers.SectionHeaders[1].Name);
		Assert.AreEqual(0, headers.SectionHeaders[1].SizeOfRawData);
		Assert.AreEqual(".reloc", headers.SectionHeaders[2].Name);
		Assert.AreEqual(".rsrc", headers.SectionHeaders[3].Name);
		Assert.AreEqual(0x3000, headers.SectionHeaders[2].VirtualAddress);
		Assert.AreEqual(0x4000, headers.SectionHeaders[3].VirtualAddress);
		Assert.AreEqual(0x4000, headers.PEHeader!.ResourceTableDirectory.RelativeVirtualAddress);
		Assert.AreEqual(headers.SectionHeaders[3].VirtualAddress + 0x2000, headers.PEHeader.SizeOfImage);
		Assert.IsTrue(PeImageTestHelpers.ReadSection(changed, ".reloc").AsSpan(28).ToArray().All(value => value == PeImageTestHelpers.RelocFill));
		Assert.IsTrue(headers.TryGetDirectoryOffset(headers.PEHeader.DebugTableDirectory, out int debugOffset));
		Assert.AreEqual(headers.SectionHeaders[2].PointerToRawData + 28, BitConverter.ToInt32(changed, debugOffset + 24));
		Assert.AreEqual(changed.Length - 4, headers.PEHeader.CertificateTableDirectory.RelativeVirtualAddress);
		Assert.AreEqual(PeImageTestHelpers.ComputeChecksum(changed), PeImageTestHelpers.StoredChecksum(changed));
		Assert.AreEqual(256, ExecutableIconReader.Read(changed)!.FindBestFit(256).Width);
	}

	[TestMethod]
	public void Replace_AnImageWithoutResources_ThrowsNotSupported()
	{
		byte[] image = PeImageTestHelpers.Build(null);
		Assert.ThrowsExactly<NotSupportedException>(() => ExecutableIconWriter.Replace(image, SmallIcon()));
	}

	[TestMethod]
	public void Replace_ResourcesWithoutAGroupIcon_AddsOneNumberedOne()
	{
		var tree = new ResourceDirectory();
		tree.GetOrAddDirectory(ResourceKey.ForId(16)).Replace(new ResourceEntry(ResourceKey.ForId(1), new ResourceDirectory()));
		byte[] image = PeImageTestHelpers.Build(tree);

		Assert.IsNull(ExecutableIconReader.Read(image));

		byte[] changed = ExecutableIconWriter.Replace(image, SmallIcon());

		ResourceDirectory read = PeImage.Open(changed).ReadResources();

		Assert.IsNotNull(read.FindDirectory(ResourceKey.ForId(14))?.FindDirectory(ResourceKey.ForId(1)));
		Assert.HasCount(2, ExecutableIconReader.Read(changed)!);
	}

	[TestMethod]
	public void Replace_TheIconsOfTheOldGroup_AreRemovedFromTheResources()
	{
		byte[] image = PeImageTestHelpers.Build(
			PeImageTestHelpers.TreeWithIcon(
				Icon(PeImageTestHelpers.Square(16, 1), PeImageTestHelpers.Square(24, 2), PeImageTestHelpers.Square(32, 3))
			)
		);

		byte[] changed = ExecutableIconWriter.Replace(image, Icon(PeImageTestHelpers.Square(64, 4)));

		ResourceDirectory icons = PeImage.Open(changed).ReadResources().FindDirectory(ResourceKey.ForId(3))!;
		Assert.HasCount(1, icons.Entries);
	}

	[TestMethod]
	public void Replace_AnImageWithAChecksum_StoresTheChecksumOfTheNewBytes()
	{
		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(SmallIcon()), new StubPeLayout { Checksum = true });

		byte[] changed = ExecutableIconWriter.Replace(image, Icon(new IconImage(width: 256, height: 256, bitsPerPixel: 32, data: new byte[0x1800])));

		Assert.AreNotEqual(PeImageTestHelpers.StoredChecksum(image), PeImageTestHelpers.StoredChecksum(changed));
		Assert.AreEqual(PeImageTestHelpers.ComputeChecksum(changed), PeImageTestHelpers.StoredChecksum(changed));
	}

	[TestMethod]
	public void Replace_AnImageWithoutAChecksum_LeavesTheFieldZero()
	{
		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(SmallIcon()));

		byte[] changed = ExecutableIconWriter.Replace(image, SmallIcon());

		Assert.AreEqual(0u, PeImageTestHelpers.StoredChecksum(changed));
	}

	[TestMethod]
	public void Replace_NoPeImage_ThrowsInvalidData() =>
		Assert.ThrowsExactly<InvalidDataException>(() => ExecutableIconWriter.Replace([1, 2, 3, 4], SmallIcon()));

	[TestMethod]
	public void Replace_AnImageLargerThanTheGroupDirectoryCanState_ThrowsArgumentException()
	{
		byte[] image = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(SmallIcon()));
		IconImageSet icon = Icon(new IconImage(width: 512, height: 512, bitsPerPixel: 32, data: new byte[] { 1 }));

		Assert.ThrowsExactly<ArgumentException>(() => ExecutableIconWriter.Replace(image, icon));
	}

	[TestMethod]
	public void Replace_ANullIcon_ThrowsArgumentNull() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => ExecutableIconWriter.Replace(PeImageTestHelpers.Build(null), null!));

	[TestMethod]
	public async Task ReplaceAsync_AFile_HoldsTheNewIconAfterwards()
	{
		string path = Path.Combine(Path.GetTempPath(), $"icons-{Guid.NewGuid():N}.exe");
		await File.WriteAllBytesAsync(path, PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(SmallIcon())), TestContext.CancellationToken);

		try
		{
			await ExecutableIconWriter.ReplaceAsync(path, Icon(PeImageTestHelpers.Square(64, 5)), cancellationToken: TestContext.CancellationToken);

			IconImageSet? read = ExecutableIconReader.Read(path);

			Assert.IsNotNull(read);
			Assert.HasCount(1, read);
			Assert.AreEqual(64, read[0].Width);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[TestMethod]
	public async Task ReplaceAsync_ACanceledToken_ThrowsCancellationAndLeavesTheFileAsItWas()
	{
		string path = Path.Combine(Path.GetTempPath(), $"icons-{Guid.NewGuid():N}.exe");
		byte[] original = PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(SmallIcon()));

		await File.WriteAllBytesAsync(path, original, TestContext.CancellationToken);

		try
		{
			using CancellationTokenSource canceled = new();

			await canceled.CancelAsync();

			await Assert.ThrowsAsync<OperationCanceledException>(() =>
				ExecutableIconWriter.ReplaceAsync(path, Icon(PeImageTestHelpers.Square(64, 5)), cancellationToken: canceled.Token)
			);

			Assert.AreSequenceEqual(original, await File.ReadAllBytesAsync(path, TestContext.CancellationToken));
		}
		finally
		{
			File.Delete(path);
		}
	}

	[TestMethod]
	public async Task ReplaceAsync_AMissingFile_ThrowsIOException()
	{
		string path = Path.Combine(Path.GetTempPath(), $"icons-{Guid.NewGuid():N}.exe");

		await Assert.ThrowsAsync<FileNotFoundException>(() =>
			ExecutableIconWriter.ReplaceAsync(path, SmallIcon(), cancellationToken: TestContext.CancellationToken)
		);
	}
}
