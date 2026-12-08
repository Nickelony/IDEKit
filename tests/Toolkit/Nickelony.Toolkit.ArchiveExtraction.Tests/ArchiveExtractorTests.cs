using System.IO.Compression;
using System.Text;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.ArchiveExtraction.Tests;

/// <summary>
/// Covers the confined extraction: every entry stays below the target folder, an archive with an escaping entry writes
/// nothing, a file is published whole or not at all, and the options, the progress and the cancellation behave.
/// </summary>
[TestClass]
public sealed class ArchiveExtractorTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static MemoryStream Zip(params (string Name, string Content)[] entries)
	{
		var stream = new MemoryStream();

		using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
		{
			foreach ((string name, string content) in entries)
			{
				ZipArchiveEntry entry = archive.CreateEntry(name);
				entry.LastWriteTime = new DateTimeOffset(2021, 3, 4, 5, 6, 8, TimeSpan.Zero);

				if (!name.EndsWith('/'))
				{
					using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
					writer.Write(content);
				}
			}
		}

		stream.Position = 0;

		return stream;
	}

	private async Task<ArchiveExtractionResult> ExtractAsync(
		MemoryStream zip,
		string target,
		ArchiveExtractionOptions? options = null,
		IProgress<ArchiveExtractionProgress>? progress = null,
		CancellationToken? token = null
	)
	{
		using var archive = new ZipArchive(zip, ZipArchiveMode.Read);

		return await new ArchiveExtractor().ExtractAsync(archive.Entries, target, options, progress, token ?? Token);
	}

	[TestMethod]
	public async Task ExtractAsync_WritesFilesAndFolders_AndReportsWhatItWrote()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");

		ArchiveExtractionResult result = await ExtractAsync(Zip(("dir/", ""), ("dir/a.txt", "alpha"), ("b.txt", "beta")), target);

		Assert.AreEqual(new ArchiveExtractionResult(FilesWritten: 2, FilesSkipped: 0, FoldersCreated: 1), result);
		Assert.AreEqual("alpha", await File.ReadAllTextAsync(Path.Combine(target, "dir", "a.txt"), Token));
		Assert.AreEqual("beta", await File.ReadAllTextAsync(Path.Combine(target, "b.txt"), Token));
		Assert.IsEmpty(Directory.GetFiles(target, "*.tmp", SearchOption.AllDirectories));
	}

	[TestMethod]
	public async Task ExtractAsync_KeepsTheModificationTimeOfTheEntry()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");

		await ExtractAsync(Zip(("a.txt", "alpha")), target);

		Assert.AreEqual(new DateTime(2021, 3, 4, 5, 6, 8, DateTimeKind.Utc), File.GetLastWriteTimeUtc(Path.Combine(target, "a.txt")));
	}

	[TestMethod]
	[DataRow("../escape.txt")]
	[DataRow("dir/../../escape.txt")]
	[DataRow("/rooted.txt")]
	[DataRow("C:/../../escape.txt")]
	[DataRow("a:b/../../escape.txt")]
	public async Task ExtractAsync_OfAnEscapingEntry_ThrowsAndWritesNothing(string name)
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");

		await Assert.ThrowsExactlyAsync<InvalidDataException>(() => ExtractAsync(Zip(("good.txt", "x"), (name, "evil")), target));

		Assert.IsFalse(Directory.Exists(target), "Not even the target folder is created for an archive with an escaping entry.");
		Assert.IsFalse(File.Exists(temp.GetFilePath("escape.txt")));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow("C:rel.txt")]
	[DataRow("C:/abs.txt")]
	[DataRow("file.txt:stream")]
	public async Task ExtractAsync_OfAColonOrADriveEntryOnWindows_ThrowsAndWritesNothing(string name)
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");

		await Assert.ThrowsExactlyAsync<InvalidDataException>(() => ExtractAsync(Zip(("good.txt", "x"), (name, "evil")), target));

		Assert.IsFalse(Directory.Exists(target), "Not even the target folder is created for an archive with an alternate stream.");
	}

	[TestMethod]
	[DataRow("   ")]
	[DataRow("bad\0name.txt")]
	[DataRow("dir/bad\0name.txt")]
	public async Task ExtractAsync_OfAnEntryNameThatNoPathCanHold_ThrowsInvalidDataAndWritesNothing(string name)
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");

		await Assert.ThrowsExactlyAsync<InvalidDataException>(() => ExtractAsync(Zip(("good.txt", "x"), (name, "evil")), target));

		Assert.IsFalse(Directory.Exists(target), "Not even the target folder is created for an archive with a name that no path can hold.");
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow("NUL")]
	[DataRow("CON")]
	[DataRow("Engine/aux.txt")]
	public async Task ExtractAsync_OfADeviceNameOnWindows_ThrowsInvalidDataAndWritesNothing(string name)
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");

		await Assert.ThrowsExactlyAsync<InvalidDataException>(() => ExtractAsync(Zip(("good.txt", "x"), (name, "evil")), target));

		Assert.IsFalse(Directory.Exists(target));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow("CON")]
	[DataRow("aux.txt")]
	[DataRow("COM1")]
	[DataRow("LPT1.log")]
	[DataRow("CON ")]
	[DataRow("PRN.tar.gz")]
	[DataRow("NUL")]
	[DataRow("CONIN$")]
	[DataRow("Engine/aux.txt")]
	[DataRow("dir\\Com9")]
	[DataRow("lpt1.log")]
	[DataRow("NUL.tar.gz")]
	[DataRow("aux.")]
	[DataRow("a/CON/b.txt")]
	public void ConfinedPathResolver_Resolve_OfADeviceNameInAnySegmentOnWindows_ThrowsInvalidData(string relativePath)
	{
		using var temp = new TemporaryFolder();

		var exception = Assert.ThrowsExactly<InvalidDataException>(() => ConfinedPathResolver.Resolve(temp.Path, relativePath));

		StringAssert.Contains(exception.Message, relativePath);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow("CONSOLE.txt")]
	[DataRow("COM10")]
	[DataRow("lpt.txt")]
	[DataRow("nul_x")]
	[DataRow("Engine/CONSOLE/a.txt")]
	public void ConfinedPathResolver_Resolve_OfANameThatOnlyStartsLikeADevice_IsAccepted(string relativePath)
	{
		using var temp = new TemporaryFolder();

		string resolved = ConfinedPathResolver.Resolve(temp.Path, relativePath);

		Assert.IsTrue(resolved.StartsWith(temp.Path, StringComparison.OrdinalIgnoreCase));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[DataRow("CON")]
	[DataRow("Engine/aux.txt")]
	public void ConfinedPathResolver_Resolve_OfADeviceNameOffWindows_StaysInsideTheFolder(string relativePath)
	{
		using var temp = new TemporaryFolder();

		string resolved = ConfinedPathResolver.Resolve(temp.Path, relativePath);

		Assert.IsTrue(resolved.StartsWith(temp.Path, StringComparison.Ordinal));
	}

	[TestMethod]
	public async Task ExtractAsync_CountsTheFoldersThatItCreatedForFolderEntriesAndForTheParentsOfFiles()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");

		ArchiveExtractionResult result = await ExtractAsync(Zip(("a/b/c.txt", "x"), ("d/", ""), ("d/e/f/", "")), target);

		Assert.AreEqual(5, result.FoldersCreated, "a and a/b for the file, d for its entry, and d/e and d/e/f for the deeper entry.");
	}

	[TestMethod]
	public async Task ExtractAsync_CountsTheSameFoldersWhateverTheOrderOfTheEntries()
	{
		using var temp = new TemporaryFolder();

		ArchiveExtractionResult fileFirst = await ExtractAsync(Zip(("a/b/c.txt", "x"), ("a/", "")), temp.GetFilePath("first"));
		ArchiveExtractionResult folderFirst = await ExtractAsync(Zip(("a/", ""), ("a/b/c.txt", "x")), temp.GetFilePath("second"));

		Assert.AreEqual(2, fileFirst.FoldersCreated);
		Assert.AreEqual(2, folderFirst.FoldersCreated);
	}

	[TestMethod]
	public async Task ExtractAsync_IntoATreeThatIsThere_CreatesAndCountsNoFolder()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");

		ArchiveExtractionResult first = await ExtractAsync(Zip(("dir/", ""), ("dir/sub/a.txt", "alpha")), target);
		ArchiveExtractionResult second = await ExtractAsync(Zip(("dir/", ""), ("dir/sub/a.txt", "beta")), target);

		Assert.AreEqual(2, first.FoldersCreated);
		Assert.AreEqual(new ArchiveExtractionResult(FilesWritten: 1, FilesSkipped: 0, FoldersCreated: 0), second);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public async Task ExtractAsync_OfAColonInAName_OffWindows_WritesItAsAnOrdinaryFileInsideTheFolder()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");

		ArchiveExtractionResult result = await ExtractAsync(Zip(("file.txt:stream", "a"), ("C:rel.txt", "b"), ("C:/abs.txt", "c")), target);

		Assert.AreEqual(3, result.FilesWritten);
		Assert.AreEqual("a", await File.ReadAllTextAsync(Path.Combine(target, "file.txt:stream"), Token));
		Assert.AreEqual("b", await File.ReadAllTextAsync(Path.Combine(target, "C:rel.txt"), Token));
		Assert.AreEqual("c", await File.ReadAllTextAsync(Path.Combine(target, "C:", "abs.txt"), Token));
	}

	[TestMethod]
	public async Task ExtractAsync_OfAFileEntryThatWouldReplaceTheTargetFolder_Throws()
	{
		using var temp = new TemporaryFolder();

		await Assert.ThrowsExactlyAsync<InvalidDataException>(() => ExtractAsync(Zip(("./", ""), (".", "x")), temp.GetFilePath("out")));
	}

	[TestMethod]
	public async Task ExtractAsync_WithoutOverwrite_KeepsAFileThatIsThere_AndCountsItAsSkipped()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");
		Directory.CreateDirectory(target);
		await File.WriteAllTextAsync(Path.Combine(target, "a.txt"), "old", Token);

		ArchiveExtractionResult result = await ExtractAsync(Zip(("a.txt", "new"), ("b.txt", "b")), target, new ArchiveExtractionOptions { Overwrite = false });

		Assert.AreEqual(1, result.FilesSkipped);
		Assert.AreEqual("old", await File.ReadAllTextAsync(Path.Combine(target, "a.txt"), Token));
		Assert.AreEqual("b", await File.ReadAllTextAsync(Path.Combine(target, "b.txt"), Token));
	}

	[TestMethod]
	public async Task ExtractAsync_ByDefault_ReplacesAFileThatIsThere()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");
		Directory.CreateDirectory(target);
		await File.WriteAllTextAsync(Path.Combine(target, "a.txt"), "old", Token);

		await ExtractAsync(Zip(("a.txt", "new")), target);

		Assert.AreEqual("new", await File.ReadAllTextAsync(Path.Combine(target, "a.txt"), Token));
	}

	[TestMethod]
	public async Task ExtractAsync_WithAPathPrefixToTrim_RemovesThePrefixAndKeepsOnlyTheNameOfAnEntryOutsideIt()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");

		await ExtractAsync(Zip(("Engine/Bin/x64/game.exe", "exe"), ("Readme.txt", "r")), target, new ArchiveExtractionOptions { PathPrefixToTrim = "Engine/Bin/" });

		Assert.IsTrue(File.Exists(Path.Combine(target, "x64", "game.exe")));
		Assert.IsTrue(File.Exists(Path.Combine(target, "Readme.txt")));
	}

	[TestMethod]
	public async Task ExtractAsync_WithAFilter_SkipsTheEntriesItRefusesWithoutCheckingTheirPath()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");

		ArchiveExtractionResult result = await ExtractAsync(
			Zip(("keep.txt", "k"), ("../skipped-and-unchecked.txt", "s")),
			target,
			new ArchiveExtractionOptions { ShouldExtract = path => path == "keep.txt" }
		);

		Assert.AreEqual(1, result.FilesWritten);
		Assert.IsTrue(File.Exists(Path.Combine(target, "keep.txt")));
	}

	[TestMethod]
	public async Task ExtractAsync_ReportsOneProgressPerEntry_IncludingTheOnesNotExtracted()
	{
		using var temp = new TemporaryFolder();
		var reports = new List<ArchiveExtractionProgress>();

		await ExtractAsync(
			Zip(("a.txt", "a"), ("b.txt", "b")),
			temp.GetFilePath("out"),
			new ArchiveExtractionOptions { ShouldExtract = path => path == "a.txt" },
			new SynchronousProgress(reports.Add)
		);

		Assert.AreEqual(new ArchiveExtractionProgress(1, 2, "a.txt"), reports[0]);
		Assert.AreEqual(new ArchiveExtractionProgress(2, 2, "b.txt"), reports[1]);
	}

	[TestMethod]
	public async Task ExtractAsync_WhenCanceledBeforeItStarts_WritesNothing()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");
		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();

		await Assert.ThrowsAsync<OperationCanceledException>(() => ExtractAsync(Zip(("a.txt", "a")), target, token: canceled.Token));

		Assert.IsFalse(Directory.Exists(target));
	}

	[TestMethod]
	public async Task ExtractAsync_WhenCanceledBetweenEntries_KeepsTheFilesDoneAndNoPartialFile()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");
		using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);

		await Assert.ThrowsAsync<OperationCanceledException>(() =>
			ExtractAsync(
				Zip(("a.txt", "a"), ("b.txt", "b")),
				target,
				progress: new SynchronousProgress(_ => cancellation.Cancel()),
				token: cancellation.Token
			)
		);

		Assert.IsTrue(File.Exists(Path.Combine(target, "a.txt")));
		Assert.IsFalse(File.Exists(Path.Combine(target, "b.txt")));
		Assert.IsEmpty(Directory.GetFiles(target, "*.tmp", SearchOption.AllDirectories));
	}

	[TestMethod]
	public async Task ExtractArchivesAsync_ExtractsEveryArchiveInOrder_SoALaterEntryReplacesAnEarlierOne()
	{
		using var temp = new TemporaryFolder();
		string first = temp.GetFilePath("one.zip");
		string second = temp.GetFilePath("two.zip");
		await File.WriteAllBytesAsync(first, Zip(("a.txt", "first"), ("only-one.txt", "1")).ToArray(), Token);
		await File.WriteAllBytesAsync(second, Zip(("a.txt", "second")).ToArray(), Token);
		string target = temp.GetFilePath("out");

		ArchiveExtractionResult result = await new ArchiveExtractor().ExtractArchivesAsync([first, second], target, cancellationToken: Token);

		Assert.AreEqual(3, result.FilesWritten);
		Assert.AreEqual("second", await File.ReadAllTextAsync(Path.Combine(target, "a.txt"), Token));
	}

	[TestMethod]
	public async Task ExtractArchivesAsync_OfAFileThatIsNoZip_ThrowsNamingIt()
	{
		using var temp = new TemporaryFolder();
		string notZip = temp.GetFilePath("broken.zip");
		await File.WriteAllTextAsync(notZip, "this is not a zip file", Token);

		var exception = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
			new ArchiveExtractor().ExtractArchivesAsync([notZip], temp.GetFilePath("out"), cancellationToken: Token)
		);

		StringAssert.Contains(exception.Message, "broken.zip");
	}

	[TestMethod]
	public async Task ExtractAsync_ADamagedEntry_ThrowsAndKeepsTheFileThatWasThere()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");
		Directory.CreateDirectory(target);
		await File.WriteAllTextAsync(Path.Combine(target, "a.txt"), "old", Token);

		byte[] zip = Zip(("a.txt", new string('x', 4096))).ToArray();

		// The first byte of the deflated data names block type 3, which deflate reserves, so the entry cannot be read.
		int data = 30 + BitConverter.ToUInt16(zip, 26) + BitConverter.ToUInt16(zip, 28);
		zip[data] = 0x07;

		await Assert.ThrowsExactlyAsync<InvalidDataException>(() => ExtractAsync(new MemoryStream(zip), target));

		Assert.AreEqual("old", await File.ReadAllTextAsync(Path.Combine(target, "a.txt"), Token));
		Assert.AreSequenceEqual(["a.txt"], Directory.GetFiles(target).Select(Path.GetFileName).ToArray(), "No staged file is left.");
	}

	[TestMethod]
	public void ConfinedPathResolver_Resolve_OfASiblingThatSharesTheNamePrefix_IsOutside()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");

		Assert.ThrowsExactly<InvalidDataException>(() => ConfinedPathResolver.Resolve(target, "../out-sibling/file.txt"));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow("file.txt:stream")]
	[DataRow("C:rel.txt")]
	[DataRow("C:/abs.txt")]
	public void ConfinedPathResolver_Resolve_OfAColonOrADrivePathOnWindows_Throws(string name)
	{
		using var temp = new TemporaryFolder();

		Assert.ThrowsExactly<InvalidDataException>(() => ConfinedPathResolver.Resolve(temp.GetFilePath("out"), name));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void ConfinedPathResolver_Resolve_OfAColonInANameOffWindows_StaysInsideTheFolder()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");

		Assert.AreEqual(Path.Combine(target, "a:b.txt"), ConfinedPathResolver.Resolve(target, "a:b.txt"));
		Assert.AreEqual(Path.Combine(target, "C:", "x.txt"), ConfinedPathResolver.Resolve(target, "C:/x.txt"));
		Assert.ThrowsExactly<InvalidDataException>(() => ConfinedPathResolver.Resolve(target, "C:/../../x.txt"));
		Assert.ThrowsExactly<InvalidDataException>(() => ConfinedPathResolver.Resolve(target, "a:b/../../out-sibling/x.txt"));
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("\t")]
	public void ConfinedPathResolver_Resolve_OfABlankEntryName_ThrowsInvalidDataAndNamesTheEntry(string name)
	{
		using var temp = new TemporaryFolder();

		InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() => ConfinedPathResolver.Resolve(temp.GetFilePath("out"), name));

		Assert.Contains("archive entry", exception.Message);
	}

	[TestMethod]
	public void ConfinedPathResolver_Resolve_OfANameThatHoldsACharacterNoPathCanContain_ThrowsInvalidDataWithTheCauseAndNamesTheEntry()
	{
		using var temp = new TemporaryFolder();

		InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() =>
			ConfinedPathResolver.Resolve(temp.GetFilePath("out"), "dir/bad\0name.txt")
		);

		Assert.Contains("dir/bad", exception.Message);
		Assert.IsNotNull(exception.InnerException);
	}

	[TestMethod]
	public async Task ExtractAsync_WithoutEntriesOrWithABlankDestination_ThrowsArgumentExceptions()
	{
		var extractor = new ArchiveExtractor();

		_ = await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () =>
			await extractor.ExtractAsync(null!, "out", cancellationToken: Token)
		);

		_ = await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await extractor.ExtractAsync([], " ", cancellationToken: Token));
	}

	[TestMethod]
	public async Task ExtractArchivesAsync_WithoutPathsOrWithABlankDestination_ThrowsArgumentExceptions()
	{
		var extractor = new ArchiveExtractor();

		_ = await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () =>
			await extractor.ExtractArchivesAsync(null!, "out", cancellationToken: Token)
		);

		_ = await Assert.ThrowsExactlyAsync<ArgumentException>(async () =>
			await extractor.ExtractArchivesAsync([], " ", cancellationToken: Token)
		);
	}

	[TestMethod]
	public async Task ExtractArchivesAsync_WithAnArchiveThatIsNotThere_ThrowsFileNotFoundOrDirectoryNotFoundAndWritesNothing()
	{
		using var temp = new TemporaryFolder();

		var extractor = new ArchiveExtractor();
		string target = temp.GetFilePath("out");

		_ = await Assert.ThrowsExactlyAsync<FileNotFoundException>(async () =>
			await extractor.ExtractArchivesAsync([temp.GetFilePath("missing.zip")], target, cancellationToken: Token)
		);

		_ = await Assert.ThrowsExactlyAsync<DirectoryNotFoundException>(async () =>
			await extractor.ExtractArchivesAsync([temp.GetFilePath("nowhere/missing.zip")], target, cancellationToken: Token)
		);

		Assert.IsFalse(Directory.Exists(target));
	}

	[TestMethod]
	public void ConfinedPathResolver_Resolve_OfAnArgumentThatIsNoEntryName_ThrowsArgumentExceptions()
	{
		using var temp = new TemporaryFolder();

		Assert.ThrowsExactly<ArgumentNullException>(() => ConfinedPathResolver.Resolve(temp.GetFilePath("out"), null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => ConfinedPathResolver.Resolve(null!, "a.txt"));
		Assert.ThrowsExactly<ArgumentException>(() => ConfinedPathResolver.Resolve(" ", "a.txt"));
	}

	[TestMethod]
	public void ConfinedPathResolver_Resolve_OfANestedPath_ReturnsTheFullPathBelowTheFolder()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");

		string resolved = ConfinedPathResolver.Resolve(target, "a/b/../c.txt");

		Assert.AreEqual(Path.Combine(target, "a", "c.txt"), resolved);
	}

	[TestMethod]
	public async Task ExtractAsync_WhenTheReplaceOfAFileHasAnUnknownEffect_ThrowsTheTypedAtomicWriteException()
	{
		using var temp = new TemporaryFolder();
		string target = temp.GetFilePath("out");
		string file = Path.Combine(target, "tomb4.exe");
		_ = Directory.CreateDirectory(target);
		File.WriteAllText(file, "old");

		// An I/O error of the replace that does not say whether it took effect, as when a program interferes.
		var primitives = new AtomicFilePrimitives { ReplaceFile = (_, _, _) => throw new IOException("held", unchecked((int)0x80131620)) };
		var writer = new AtomicFileWriter(primitives);
		using var archive = new ZipArchive(Zip(("tomb4.exe", "new")), ZipArchiveMode.Read);

		var exception = await Assert.ThrowsExactlyAsync<AtomicWriteException>(() =>
			new ArchiveExtractor(writer).ExtractAsync(archive.Entries, target, null, null, Token)
		);

		Assert.AreEqual(AtomicWriteOutcome.PublishStateUnknown, exception.Outcome);
		Assert.AreEqual(file, exception.DestinationPath);
		StringAssert.Contains(exception.Message, file);
		Assert.IsInstanceOfType<IOException>(exception.InnerException);
	}

	private sealed class SynchronousProgress(Action<ArchiveExtractionProgress> handler) : IProgress<ArchiveExtractionProgress>
	{
		public void Report(ArchiveExtractionProgress value) => handler(value);
	}
}
