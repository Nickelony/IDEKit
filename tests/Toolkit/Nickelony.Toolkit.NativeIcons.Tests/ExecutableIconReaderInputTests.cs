using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Covers the two inputs of the reader: a path, which the reader reads in parts, and an image in memory, which it reads in
/// place. Both return what a parse of the whole image returns, and neither holds a copy of the image.
/// </summary>
[TestClass]
public sealed class ExecutableIconReaderInputTests
{
	private const int HeadersEnd = 0x400;
	private const int SizeOfRawData = 16;
	private const int PointerToRawData = 20;
	private const int PayloadLength = 16 * 1024 * 1024;

	private static readonly uint[] s_hostileValues = [0u, 1u, 3u, 0x7FFFFFFFu, 0x80000000u, 0xFFFFFFFFu];

	public required TestContext TestContext { get; set; }

	private static byte[] BuiltImage(StubPeLayout? layout = null)
	{
		var icon = new IconImageSet([PeImageTestHelpers.Square(16, 1), PeImageTestHelpers.Square(48, 2)]);
		return PeImageTestHelpers.Build(PeImageTestHelpers.TreeWithIcon(icon), layout);
	}

	[TestMethod]
	public void Read_BuiltImagesAndRealFiles_ReturnTheFramesOfAParseOfTheWholeImage()
	{
		using var folder = new TemporaryFolder("input-");

		List<string> paths = [];
		int index = 0;

		foreach (byte[] image in BuiltImages())
		{
			string path = folder.GetFilePath($"built{index++}.bin");

			File.WriteAllBytes(path, image);
			paths.Add(path);
		}

		paths.AddRange(RealFiles().Where(File.Exists));

		List<string> failures = [];
		int icons = 0;

		foreach (string path in paths)
		{
			byte[] bytes = File.ReadAllBytes(path);

			Outcome expected = Run(() => IconResources.Extract(PeImage.Open(bytes).ReadResources()));
			Outcome fromPath = Run(() => ExecutableIconReader.Read(path));
			Outcome fromBytes = Run(() => ExecutableIconReader.Read(bytes));

			failures.AddRange(Differences(subject: path, what: "the path", expected, actual: fromPath));
			failures.AddRange(Differences(subject: path, what: "the bytes", expected, actual: fromBytes));

			if (ExecutableIconReader.IsSigned(bytes) != PeImage.Open(bytes).IsSigned)
				failures.Add($"{Path.GetFileName(path)}: IsSigned differs.");

			icons += expected.Set is null ? 0 : 1;
		}

		TestContext.WriteLine($"{paths.Count} files compared, {icons} of them hold an icon.");

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
		Assert.IsGreaterThan(0, icons);
	}

	[TestMethod]
	[DataRow(0x1000)]
	[DataRow(0x20000)]
	public void Read_HeadersThatLieFarBehindTheDosHeader_ReturnTheIcon(int headerStart)
	{
		byte[] image = MoveHeaders(BuiltImage(), headerStart);

		using var folder = new TemporaryFolder("input-");
		string path = folder.GetFilePath("moved.bin");

		File.WriteAllBytes(path, image);

		IconImageSet? fromBytes = ExecutableIconReader.Read(image);
		IconImageSet? fromPath = ExecutableIconReader.Read(path);

		Assert.IsNotNull(fromBytes);
		Assert.IsNotNull(fromPath);
		Assert.HasCount(2, fromBytes);
		Assert.HasCount(2, fromPath);
		Assert.AreEqual(48, fromPath[1].Width);
	}

	[TestMethod]
	public void Read_AManagedAssemblyThatHoldsNoIcon_ReturnsNullFromThePathAndFromTheBytes()
	{
		string path = typeof(object).Assembly.Location;

		Assert.IsNull(ExecutableIconReader.Read(path));
		Assert.IsNull(ExecutableIconReader.Read(File.ReadAllBytes(path)));
	}

	[TestMethod]
	public void Read_APathWithAnyHostileHeaderField_BehavesAsTheBytesDo()
	{
		byte[] image = BuiltImage();

		using var folder = new TemporaryFolder("input-");

		string path = folder.GetFilePath("hostile.bin");
		List<string> failures = [];

		for (int offset = 0; offset < HeadersEnd; offset += 4)
		{
			foreach (uint value in s_hostileValues)
			{
				byte[] mutated = (byte[])image.Clone();
				BinaryPrimitives.WriteUInt32LittleEndian(mutated.AsSpan(offset), value);

				File.WriteAllBytes(path, mutated);

				Outcome fromBytes = Run(() => ExecutableIconReader.Read(mutated));
				Outcome fromPath = Run(() => ExecutableIconReader.Read(path));

				failures.AddRange(Differences(subject: $"0x{offset:X} = 0x{value:X}", what: "the path", expected: fromBytes, actual: fromPath));
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.Take(20)));
	}

	[TestMethod]
	public void Read_AResourceSectionThatStartsPastTheEndOfTheFile_ThrowsInvalidData()
	{
		byte[] image = BuiltImage();

		SetSectionField(image, name: ".rsrc", field: PointerToRawData, value: image.Length + 0x1000);

		using var folder = new TemporaryFolder("input-");
		string path = folder.GetFilePath("past-the-end.bin");

		File.WriteAllBytes(path, image);

		Assert.ThrowsExactly<InvalidDataException>(() => ExecutableIconReader.Read(image));
		Assert.ThrowsExactly<InvalidDataException>(() => ExecutableIconReader.Read(path));
	}

	[TestMethod]
	public void Read_AFileThatEndsInsideItsHeadersOrItsResourceSection_ThrowsInvalidDataFromThePathAndFromTheBytes()
	{
		byte[] image = BuiltImage();

		using var folder = new TemporaryFolder("input-");

		string path = folder.GetFilePath("short.bin");
		List<string> failures = [];

		// The cuts run through the DOS header, the headers, the section table, the code and the resources.
		foreach (int length in new[] { 0, 1, 0x20, 0x3C, 0x40, 0x84, 0x100, 0x1C0, 0x1D8, 0x200, 0x400, 0x500, 0x600, 0x610, 0x6F0 })
		{
			byte[] cut = image.AsSpan(0, Math.Min(length, image.Length)).ToArray();

			File.WriteAllBytes(path, cut);

			Outcome fromBytes = Run(() => ExecutableIconReader.Read(cut));
			Outcome fromPath = Run(() => ExecutableIconReader.Read(path));

			if (fromBytes.Exception is not null and not InvalidDataException)
				failures.Add($"{length}: the bytes threw {fromBytes.Exception.GetType().Name}.");

			failures.AddRange(Differences(subject: $"a cut at 0x{length:X}", what: "the path", expected: fromBytes, actual: fromPath));
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DataRow((ushort)0xF0)]
	[DataRow((ushort)0xE8)]
	[DataRow((ushort)0xE0)]
	public void Read_AClrHeaderWhateverSizeTheOptionalHeaderStates_ReturnsTheIconAsTheWriterDoes(ushort stated)
	{
		byte[] image = BuiltImage();

		int pe = BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(0x3C));
		int clrEntry = pe + 24 + 112 + (14 * 8);

		BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(pe + 20), stated);

		BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(clrEntry), 0x1100);
		BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(clrEntry + 4), 72);

		// IMAGE_COR20_HEADER in the code section: size, version, and the metadata directory.
		Span<byte> header = image.AsSpan(0x500);

		BinaryPrimitives.WriteInt32LittleEndian(header, 72);

		BinaryPrimitives.WriteUInt16LittleEndian(header[4..], 2);
		BinaryPrimitives.WriteUInt16LittleEndian(header[6..], 5);

		BinaryPrimitives.WriteInt32LittleEndian(header[8..], 0x1180);
		BinaryPrimitives.WriteInt32LittleEndian(header[12..], 0x20);

		using var folder = new TemporaryFolder("input-");
		string path = folder.GetFilePath("clr.bin");

		File.WriteAllBytes(path, image);

		Assert.HasCount(2, ExecutableIconReader.Read(image)!);
		Assert.HasCount(2, ExecutableIconReader.Read(path)!);
		Assert.IsFalse(ExecutableIconReader.IsSigned(image));

		// The writer reads the same image through the whole-file parse and does not refuse it.
		Assert.IsNotEmpty(ExecutableIconWriter.Replace(image, new IconImageSet([PeImageTestHelpers.Square(16, 1)])));
	}

	[TestMethod]
	public void Read_AResourceSectionLargerThanTheCeiling_ThrowsInvalidDataThatNamesTheLimit()
	{
		byte[] image = BuiltImage();

		SetSectionField(image, name: ".rsrc", field: SizeOfRawData, value: 257 * 1024 * 1024);

		using var folder = new TemporaryFolder("input-");
		string path = folder.GetFilePath("huge-section.bin");

		File.WriteAllBytes(path, image);

		// The file is extended without writing the bytes, so the section that the header states lies inside it.
		using (var file = new FileStream(path, mode: FileMode.Open, access: FileAccess.Write, share: FileShare.None))
			file.SetLength(0x600 + (258L * 1024 * 1024));

		var refusal = Assert.ThrowsExactly<InvalidDataException>(() => ExecutableIconReader.Read(path));

		Assert.Contains("256 MiB", refusal.Message);
	}

	[TestMethod]
	public void Read_AMissingFile_ThrowsFileNotFound() =>
		Assert.ThrowsExactly<FileNotFoundException>(() => ExecutableIconReader.Read(Path.Combine(Path.GetTempPath(), $"no-{Guid.NewGuid():N}.bin")));

	[TestMethod]
	public void Read_AFileThatAnotherReaderHoldsOpen_ReturnsTheIcon()
	{
		using var folder = new TemporaryFolder("input-");
		string path = folder.GetFilePath("shared.bin");

		File.WriteAllBytes(path, BuiltImage());

		using var other = new FileStream(path, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.Read);

		Assert.HasCount(2, ExecutableIconReader.Read(path)!);
	}

	[TestMethod]
	public void Read_AFileWithALargeOverlay_AllocatesFarLessThanTheFileHolds()
	{
		byte[] image = BuiltImage(new StubPeLayout { Payload = new byte[PayloadLength] });

		using var folder = new TemporaryFolder("input-");
		string path = folder.GetFilePath("overlay.bin");

		File.WriteAllBytes(path, image);

		// The first read of each kind loads what the later ones reuse.
		_ = ExecutableIconReader.Read(path);
		_ = ExecutableIconReader.Read(image);

		long fromPath = Allocated(() => ExecutableIconReader.Read(path));
		long fromBytes = Allocated(() => ExecutableIconReader.Read(image));

		TestContext.WriteLine($"Reading an image of {image.Length} bytes allocated {fromPath} bytes from the path and {fromBytes} from the bytes.");

		Assert.IsLessThan(PayloadLength / 16, fromPath);
		Assert.IsLessThan(PayloadLength / 16, fromBytes);
	}

	private static IEnumerable<byte[]> BuiltImages()
	{
		yield return BuiltImage();
		yield return BuiltImage(new StubPeLayout { Pe32 = true });
		yield return BuiltImage(new StubPeLayout { FullHeaders = true });

		yield return BuiltImage(
			new StubPeLayout
			{
				Flat = true,
				RelocVirtualAddress = StubPeLayout.DirectlyAfterResources,
				BaseRelocations = true,
			}
		);

		yield return BuiltImage(
			new StubPeLayout
			{
				RelocVirtualAddress = 0x3000,
				Checksum = true,
				Overlay = new byte[64],
				Payload = new byte[5000],
			}
		);

		yield return BuiltImage(new StubPeLayout { Certificate = new byte[16] });
		yield return PeImageTestHelpers.Build(null);
		yield return PeImageTestHelpers.BuildWithSection(ResourceTreeTestHelpers.RepeatedSubdirectories(200));
	}

	private static IEnumerable<string> RealFiles()
	{
		yield return typeof(object).Assembly.Location;
		yield return typeof(ExecutableIconReader).Assembly.Location;
		yield return typeof(ExecutableIconReaderInputTests).Assembly.Location;

		if (!OperatingSystem.IsWindows())
			yield break;

		string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

		yield return Path.Combine(windows, "explorer.exe");
		yield return Path.Combine(Environment.SystemDirectory, "notepad.exe");
		yield return Path.Combine(Environment.SystemDirectory, "hostname.exe");
		yield return Path.Combine(Environment.SystemDirectory, "mspaint.exe");
		yield return Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet.exe"));
	}

	private static byte[] MoveHeaders(byte[] image, int newStart)
	{
		int oldStart = BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(0x3C));
		int delta = newStart - oldStart;

		byte[] moved = new byte[image.Length + delta];

		image.AsSpan(0, 0x40).CopyTo(moved);
		image.AsSpan(oldStart).CopyTo(moved.AsSpan(newStart));

		BinaryPrimitives.WriteInt32LittleEndian(moved.AsSpan(0x3C), newStart);

		int sections = BinaryPrimitives.ReadUInt16LittleEndian(moved.AsSpan(newStart + 6));
		int table = newStart + 24 + BinaryPrimitives.ReadUInt16LittleEndian(moved.AsSpan(newStart + 20));

		for (int i = 0; i < sections; i++)
		{
			Span<byte> pointer = moved.AsSpan(table + (i * 40) + PointerToRawData);
			BinaryPrimitives.WriteInt32LittleEndian(pointer, BinaryPrimitives.ReadInt32LittleEndian(pointer) + delta);
		}

		return moved;
	}

	private static void SetSectionField(byte[] image, string name, int field, int value)
	{
		var headers = PeImageTestHelpers.Headers(image);
		int table = headers.PEHeaderStartOffset + headers.CoffHeader.SizeOfOptionalHeader;

		for (int i = 0; i < headers.SectionHeaders.Length; i++)
		{
			if (headers.SectionHeaders[i].Name == name)
				BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(table + (i * 40) + field), value);
		}
	}

	private static long Allocated(Action action)
	{
		GC.Collect();

		long before = GC.GetAllocatedBytesForCurrentThread();

		action();

		return GC.GetAllocatedBytesForCurrentThread() - before;
	}

	private static Outcome Run(Func<IconImageSet?> read)
	{
		try
		{
			return new Outcome(read(), null);
		}
		catch (Exception exception)
		{
			return new Outcome(null, exception);
		}
	}

	private static IEnumerable<string> Differences(string subject, string what, Outcome expected, Outcome actual)
	{
		string name = Path.GetFileName(subject);

		if (expected.Exception?.GetType() != actual.Exception?.GetType())
		{
			yield return $"{name}: {what} threw {actual.Exception?.GetType().Name ?? "nothing"} where {expected.Exception?.GetType().Name ?? "nothing"} was expected.";
			yield break;
		}

		bool expectedHasIcon = expected.Set is not null;
		bool actualHasIcon = actual.Set is not null;

		if (expectedHasIcon != actualHasIcon)
		{
			yield return $"{name}: {what} returned {(actual.Set is null ? "no icon" : "an icon")} where the other did not.";
			yield break;
		}

		if (expected.Set is null || actual.Set is null)
			yield break;

		if (expected.Set.Count != actual.Set.Count)
		{
			yield return $"{name}: {what} returned {actual.Set.Count} images where {expected.Set.Count} were expected.";
			yield break;
		}

		for (int i = 0; i < expected.Set.Count; i++)
		{
			IconImage left = expected.Set[i];
			IconImage right = actual.Set[i];

			if (
				left.Width != right.Width
				|| left.Height != right.Height
				|| left.BitsPerPixel != right.BitsPerPixel
				|| !left.Data.Span.SequenceEqual(right.Data.Span)
			)
			{
				yield return $"{name}: {what} returned another image at index {i}.";
			}
		}
	}

	private sealed record Outcome(IconImageSet? Set, Exception? Exception);
}
