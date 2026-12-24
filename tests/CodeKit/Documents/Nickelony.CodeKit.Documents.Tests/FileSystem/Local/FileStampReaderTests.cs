using Nickelony.CodeKit.Documents.FileSystem;
using static Nickelony.CodeKit.Documents.Tests.FileSystemTestHelpers;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the stamp reader directly: that a stamp describes the bytes it came with, and the states of a missing path
/// and a directory.
/// </summary>
[TestClass]
public sealed class FileStampReaderTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task ReadAsync_OfAFile_ReturnsTheBytesWithAStampOfThoseBytes()
	{
		using var temp = new TemporaryFolder();

		string path = Path.Combine(temp.Path, "file.bin");
		byte[] bytes = [.. Enumerable.Range(0, 200_000).Select(index => (byte)(index % 251))];

		await File.WriteAllBytesAsync(path, bytes, TestContext.CancellationToken);

		FileReadResult result = await FileStampReader.ReadAsync(path, TestContext.CancellationToken);

		Assert.IsTrue(result.OnDiskStamp.Exists);
		Assert.AreEqual(bytes.Length, result.OnDiskStamp.Length);
		Assert.AreEqual(HashOf(bytes), result.OnDiskStamp.ContentHash);
		Assert.AreEqual(File.GetLastWriteTimeUtc(path), result.OnDiskStamp.LastWriteTimeUtc);
		Assert.IsTrue(bytes.AsSpan().SequenceEqual(result.RawBytes!.Value.Span));
	}

	[TestMethod]
	public async Task ReadAsync_OfAnEmptyFile_ReturnsTheStampOfNoBytes()
	{
		using var temp = new TemporaryFolder();
		string path = Path.Combine(temp.Path, "empty.txt");
		await File.WriteAllBytesAsync(path, [], TestContext.CancellationToken);

		FileReadResult result = await FileStampReader.ReadAsync(path, TestContext.CancellationToken);

		Assert.AreEqual(0, result.OnDiskStamp.Length);
		Assert.AreEqual(HashOf([]), result.OnDiskStamp.ContentHash);
		Assert.HasCount(0, result.RawBytes!.Value);
	}

	[TestMethod]
	public async Task ReadAsync_WhileAWriterAppends_ReturnsAStampOfTheBytesItReturned()
	{
		using var temp = new TemporaryFolder();
		string path = Path.Combine(temp.Path, "growing.log");
		await File.WriteAllBytesAsync(path, new byte[1024], TestContext.CancellationToken);

		using var stopWriting = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

		var writer = Task.Run(
			async () =>
			{
				await using FileStream stream = new(
					path,
					mode: FileMode.Append,
					access: FileAccess.Write,
					share: FileShare.ReadWrite | FileShare.Delete
				);

				byte[] chunk = new byte[7];

				while (!stopWriting.IsCancellationRequested)
				{
					await stream.WriteAsync(chunk, CancellationToken.None);
					await stream.FlushAsync(CancellationToken.None);
				}
			},

			TestContext.CancellationToken
		);

		try
		{
			for (int attempt = 0; attempt < 300; attempt++)
			{
				FileReadResult result = await FileStampReader.ReadAsync(path, TestContext.CancellationToken);
				ReadOnlyMemory<byte> bytes = result.RawBytes!.Value;

				Assert.AreEqual(bytes.Length, result.OnDiskStamp.Length, $"attempt {attempt}");
				Assert.AreEqual(HashOf(bytes.Span), result.OnDiskStamp.ContentHash, $"attempt {attempt}");
			}
		}
		finally
		{
			await stopWriting.CancelAsync();
			await writer;
		}
	}

	[TestMethod]
	public async Task ReadAsync_AndCaptureAsync_WhileFilesTakeThePlace_ReportTheTimeOfTheFileThatTheyRead()
	{
		using var temp = new TemporaryFolder();
		string path = Path.Combine(temp.Path, "replaced.bin");
		DateTime start = new(year: 2001, month: 1, day: 1, hour: 0, minute: 0, second: 0, kind: DateTimeKind.Utc);

		// Each file is as long as the others and has a time of its own, so a stamp that joins two of them names a content that was never at that time.
		string[] hashes = [.. Enumerable.Range(0, 200).Select(index => HashOf(ContentOf(index)))];

		await PlaceAsync(0);

		using var stopPlacing = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

		var placer = Task.Run(
			async () =>
			{
				for (int count = 1; !stopPlacing.IsCancellationRequested; count++)
					await PlaceAsync(count % hashes.Length);
			},

			TestContext.CancellationToken
		);

		try
		{
			for (int attempt = 0; attempt < 2000; attempt++)
			{
				FileStamp stamp =
					attempt % 2 == 0
						? (await FileStampReader.ReadAsync(path, TestContext.CancellationToken)).OnDiskStamp
						: await FileStampReader.CaptureAsync(path, TestContext.CancellationToken);

				Assert.AreEqual(hashes[(int)(stamp.LastWriteTimeUtc!.Value - start).TotalMinutes], stamp.ContentHash, $"attempt {attempt}");
			}
		}
		finally
		{
			await stopPlacing.CancelAsync();
			await placer;
		}

		static byte[] ContentOf(int index) => [.. Enumerable.Repeat((byte)index, 4096)];

		async Task PlaceAsync(int index)
		{
			string prepared = Path.Combine(temp.Path, $"{index}.prepared");

			await File.WriteAllBytesAsync(prepared, ContentOf(index), CancellationToken.None);
			File.SetLastWriteTimeUtc(prepared, start.AddMinutes(index));
			File.Move(prepared, path, overwrite: true);
		}
	}

	[TestMethod]
	public async Task CaptureAsync_OfAFile_EqualsTheStampOfAReadOfTheSameBytes()
	{
		using var temp = new TemporaryFolder();
		string path = Path.Combine(temp.Path, "file.txt");
		await File.WriteAllTextAsync(path, "content", TestContext.CancellationToken);

		FileStamp captured = await FileStampReader.CaptureAsync(path, TestContext.CancellationToken);
		FileReadResult read = await FileStampReader.ReadAsync(path, TestContext.CancellationToken);

		Assert.AreEqual(read.OnDiskStamp, captured);
		Assert.AreEqual(HashOf("content"u8), captured.ContentHash);
	}

	[TestMethod]
	public async Task ReadAsync_OfAMissingPathAndOfADirectory_ReportsEachStateOnItsOwn()
	{
		using var temp = new TemporaryFolder();

		FileReadResult missing = await FileStampReader.ReadAsync(Path.Combine(temp.Path, "absent.txt"), TestContext.CancellationToken);
		FileReadResult directory = await FileStampReader.ReadAsync(temp.Path, TestContext.CancellationToken);

		Assert.AreEqual(FileStamp.Missing, missing.OnDiskStamp);
		Assert.IsFalse(missing.IsDirectory);
		Assert.IsTrue(directory.IsDirectory);
	}

	[TestMethod]
	public async Task CaptureAsync_OfAMissingPathAndOfADirectory_ReportsEachStateOnItsOwn()
	{
		using var temp = new TemporaryFolder();

		Assert.AreEqual(FileStamp.Missing, await FileStampReader.CaptureAsync(Path.Combine(temp.Path, "absent.txt"), TestContext.CancellationToken));
		Assert.AreEqual(FileStamp.Directory, await FileStampReader.CaptureAsync(temp.Path, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task CaptureProbedFileAsync_OfAFileThatVanishedAfterTheProbe_ReportsItMissingInsteadOfFailing()
	{
		using var temp = new TemporaryFolder();

		// The probe found the path, then the file went away; the open fails with FileNotFoundException.
		Assert.AreEqual(
			FileStamp.Missing,
			await FileStampReader.CaptureProbedFileAsync(Path.Combine(temp.Path, "vanished.txt"), TestContext.CancellationToken)
		);

		// A directory that went away with it fails the open with DirectoryNotFoundException.
		Assert.AreEqual(
			FileStamp.Missing,
			await FileStampReader.CaptureProbedFileAsync(Path.Combine(temp.Path, "vanished", "file.txt"), TestContext.CancellationToken)
		);
	}

	[TestMethod]
	public async Task CaptureProbedFileAsync_OfAnUnreadableFile_StillFails()
	{
		using var temp = new TemporaryFolder();
		string path = Path.Combine(temp.Path, "locked.txt");
		await File.WriteAllTextAsync(path, "content", TestContext.CancellationToken);

		// Only a vanished file is a state of its own; a file that exists but cannot be opened is a failure the caller must see.
		await using FileStream exclusive = new(path, mode: FileMode.Open, access: FileAccess.ReadWrite, share: FileShare.None);

		await Assert.ThrowsAsync<IOException>(() => FileStampReader.CaptureProbedFileAsync(path, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task ReadAsync_WithACanceledToken_Throws()
	{
		using var temp = new TemporaryFolder();
		string path = Path.Combine(temp.Path, "file.txt");
		await File.WriteAllTextAsync(path, "content", TestContext.CancellationToken);

		await Assert.ThrowsAsync<OperationCanceledException>(() => FileStampReader.ReadAsync(path, new CancellationToken(canceled: true)));
	}

	[TestMethod]
	public async Task ShapeDiffers_ProvesAMismatchOfKindLengthOrWriteTimeOnly()
	{
		using var temp = new TemporaryFolder();
		string path = Path.Combine(temp.Path, "file.txt");
		await File.WriteAllTextAsync(path, "content", TestContext.CancellationToken);
		FileStamp stamp = await FileStampReader.CaptureAsync(path, TestContext.CancellationToken);

		Assert.IsFalse(FileStampReader.ShapeDiffers(path, stamp));
		Assert.IsFalse(FileStampReader.ShapeDiffers(path, stamp with { ContentHash = "another hash" }), "The content hash is not part of the probe.");
		Assert.IsTrue(FileStampReader.ShapeDiffers(path, stamp with { Length = stamp.Length + 1 }));
		Assert.IsTrue(FileStampReader.ShapeDiffers(path, stamp with { LastWriteTimeUtc = stamp.LastWriteTimeUtc!.Value.AddSeconds(1) }));
		Assert.IsTrue(FileStampReader.ShapeDiffers(path, FileStamp.Missing));
		Assert.IsTrue(FileStampReader.ShapeDiffers(path, FileStamp.Directory));
		Assert.IsTrue(FileStampReader.ShapeDiffers(temp.Path, stamp));
		Assert.IsFalse(FileStampReader.ShapeDiffers(temp.Path, FileStamp.Directory));
		Assert.IsFalse(FileStampReader.ShapeDiffers(Path.Combine(temp.Path, "absent.txt"), FileStamp.Missing));
		Assert.IsTrue(FileStampReader.ShapeDiffers(Path.Combine(temp.Path, "absent.txt"), stamp));
	}

	[TestMethod]
	public async Task ShapeDiffers_OfAFileLink_ReadsTheLengthAndTimeOfTheTarget()
	{
		using var temp = new TemporaryFolder();

		string target = Path.Combine(temp.Path, "target.txt");
		string link = Path.Combine(temp.Path, "link.txt");

		await File.WriteAllTextAsync(target, "content", TestContext.CancellationToken);

		if (!TryCreateFileLink(link, target))
			Assert.Inconclusive("The session may not create a symbolic link to a file.");

		FileStamp stamp = await FileStampReader.CaptureAsync(link, TestContext.CancellationToken);

		Assert.AreEqual(new FileInfo(target).Length, stamp.Length);
		Assert.IsFalse(FileStampReader.ShapeDiffers(link, stamp), "A link whose target is unchanged agrees with its own stamp.");

		await File.WriteAllTextAsync(target, "longer content", TestContext.CancellationToken);

		Assert.IsTrue(FileStampReader.ShapeDiffers(link, stamp), "A change of the target shows through the link.");
	}

	[TestMethod]
	public async Task CaptureOrNullAsync_OfAMissingPathAndOfAFile_ReturnsTheStamp()
	{
		using var temp = new TemporaryFolder();
		string path = Path.Combine(temp.Path, "file.txt");
		await File.WriteAllTextAsync(path, "content", TestContext.CancellationToken);

		Assert.AreEqual(FileStamp.Missing, await FileStampReader.CaptureOrNullAsync(Path.Combine(temp.Path, "absent.txt")));
		Assert.AreEqual(await FileStampReader.CaptureAsync(path, TestContext.CancellationToken), await FileStampReader.CaptureOrNullAsync(path));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task CaptureOrNullAsync_OfAFileThatCannotBeRead_ReturnsNull()
	{
		using var temp = new TemporaryFolder();
		string path = Path.Combine(temp.Path, "locked.txt");
		await File.WriteAllTextAsync(path, "content", TestContext.CancellationToken);

		await using FileStream exclusive = new(path, mode: FileMode.Open, access: FileAccess.ReadWrite, share: FileShare.None);

		Assert.IsNull(await FileStampReader.CaptureOrNullAsync(path));
	}
}
