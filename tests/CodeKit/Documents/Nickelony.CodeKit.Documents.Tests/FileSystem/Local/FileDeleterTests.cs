using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using static Nickelony.CodeKit.Documents.Tests.FileSystemTestHelpers;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the deleter directly: that a file goes only under its expected stamp, and what a directory and a file
/// do to the other delete.
/// </summary>
[TestClass]
public sealed class FileDeleterTests
{
	public required TestContext TestContext { get; set; }

	private async Task<(string Path, FileStamp Stamp)> FileAsync(TemporaryFolder temp, string text)
	{
		string path = Path.Combine(temp.Path, "file.txt");
		await File.WriteAllTextAsync(path, text, TestContext.CancellationToken);

		return (path, await FileStampReader.CaptureAsync(path, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task DeleteAsync_UnderTheExpectedStamp_DeletesTheFile()
	{
		using var temp = new TemporaryFolder();
		(string path, FileStamp expected) = await FileAsync(temp, "content");

		FileDeleteResult result = await new FileDeleter(Primitives()).DeleteAsync(path, expected, TestContext.CancellationToken);

		Assert.AreEqual(FileDeleteOutcome.Deleted, result.Outcome);
		Assert.IsFalse(File.Exists(path));
	}

	[TestMethod]
	public async Task DeleteAsync_OfAFileThatChanged_ReportsAConflictAndKeepsTheFile()
	{
		using var temp = new TemporaryFolder();
		(string path, FileStamp expected) = await FileAsync(temp, "content");
		await File.WriteAllTextAsync(path, "changed by someone else", TestContext.CancellationToken);
		int deletes = 0;

		FileDeleteResult result = await new FileDeleter(Primitives(deleteFile: _ => deletes++)).DeleteAsync(
			path,
			expected,
			TestContext.CancellationToken
		);

		Assert.AreEqual(FileDeleteOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(await FileStampReader.CaptureAsync(path, TestContext.CancellationToken), result.ObservedOnDiskStamp);
		Assert.AreEqual(0, deletes);
		Assert.IsTrue(File.Exists(path));
	}

	[TestMethod]
	public async Task DeleteAsync_OfAFileThatAnotherProgramWritesWhileItIsRead_ReportsAConflictAndKeepsTheFile()
	{
		using var temp = new TemporaryFolder();
		(string path, FileStamp expected) = await FileAsync(temp, "content");

		FileSystemPrimitives primitives = Primitives() with
		{
			CaptureStampAsync = async (captured, token) =>
			{
				FileStamp stamp = await FileStampReader.CaptureAsync(captured, token);

				if (stamp == expected)
					await File.WriteAllTextAsync(captured, "newer text", token);

				return stamp;
			},
		};

		FileDeleteResult result = await new FileDeleter(primitives).DeleteAsync(path, expected, TestContext.CancellationToken);

		Assert.AreEqual(FileDeleteOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(HashOf("newer text"u8), result.ObservedOnDiskStamp!.Value.ContentHash);
		Assert.AreEqual("newer text", await File.ReadAllTextAsync(path, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task DeleteAsync_OfAnAbsentFileUnderTheMissingStamp_ReportsDeletedWithoutDeleting()
	{
		using var temp = new TemporaryFolder();
		int deletes = 0;

		FileDeleteResult result = await new FileDeleter(Primitives(deleteFile: _ => deletes++)).DeleteAsync(
			Path.Combine(temp.Path, "absent.txt"),
			FileStamp.Missing,
			TestContext.CancellationToken
		);

		Assert.AreEqual(FileDeleteOutcome.Deleted, result.Outcome);
		Assert.AreEqual(0, deletes);
	}

	[TestMethod]
	public async Task DeleteAsync_OfADirectory_FailsWithTheDirectoryCode()
	{
		using var temp = new TemporaryFolder();

		FileDeleteResult result = await new FileDeleter(Primitives()).DeleteAsync(temp.Path, FileStamp.Directory, TestContext.CancellationToken);

		Assert.AreEqual(FileDeleteOutcome.DeleteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.IsDirectory, result.Failure!.Code);
		Assert.IsTrue(Directory.Exists(temp.Path));
	}

	[TestMethod]
	public async Task DeleteAsync_WhenTheDeleteFailsOnceTransiently_RunsAgain()
	{
		using var temp = new TemporaryFolder();

		(string path, FileStamp expected) = await FileAsync(temp, "content");
		int calls = 0;

		var deleter = new FileDeleter(
			Primitives(deleteFile: target =>
			{
				if (++calls == 1)
					throw new IOException("The file is in use.", SharingViolation);

				File.Delete(target);
			})
		);

		FileDeleteResult result = await deleter.DeleteAsync(path, expected, TestContext.CancellationToken);

		Assert.AreEqual(FileDeleteOutcome.Deleted, result.Outcome);
		Assert.AreEqual(2, calls);
		Assert.IsFalse(File.Exists(path));
	}

	[TestMethod]
	public async Task DeleteAsync_WhenAccessIsDenied_FailsWithTheAccessCode()
	{
		using var temp = new TemporaryFolder();
		(string path, FileStamp expected) = await FileAsync(temp, "content");

		var deleter = new FileDeleter(Primitives(deleteFile: _ => throw new UnauthorizedAccessException("The file is read-only.")));

		FileDeleteResult result = await deleter.DeleteAsync(path, expected, TestContext.CancellationToken);

		Assert.AreEqual(FileDeleteOutcome.DeleteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		Assert.IsTrue(File.Exists(path));
	}

	[TestMethod]
	public async Task DeleteAsync_WithACanceledToken_ReportsCanceledAndKeepsTheFile()
	{
		using var temp = new TemporaryFolder();
		(string path, FileStamp expected) = await FileAsync(temp, "content");

		FileDeleteResult result = await new FileDeleter(Primitives()).DeleteAsync(path, expected, new CancellationToken(canceled: true));

		Assert.AreEqual(FileDeleteOutcome.Canceled, result.Outcome);
		Assert.IsTrue(File.Exists(path));
	}

	[TestMethod]
	public async Task DeleteDirectoryAsync_RemovesTheDirectoryWithItsContent()
	{
		using var temp = new TemporaryFolder();
		string directory = Directory.CreateDirectory(Path.Combine(temp.Path, "folder", "nested")).FullName;
		await File.WriteAllTextAsync(Path.Combine(directory, "file.txt"), "content", TestContext.CancellationToken);

		FileDeleteResult result = await FileDeleter.DeleteDirectoryAsync(Path.Combine(temp.Path, "folder"), TestContext.CancellationToken);

		Assert.AreEqual(FileDeleteOutcome.Deleted, result.Outcome);
		Assert.IsFalse(Directory.Exists(Path.Combine(temp.Path, "folder")));
	}

	[TestMethod]
	public async Task DeleteDirectoryAsync_OfAnAbsentDirectory_ReportsDeleted()
	{
		using var temp = new TemporaryFolder();

		FileDeleteResult result = await FileDeleter.DeleteDirectoryAsync(Path.Combine(temp.Path, "absent"), TestContext.CancellationToken);

		Assert.AreEqual(FileDeleteOutcome.Deleted, result.Outcome);
	}

	[TestMethod]
	public async Task DeleteDirectoryAsync_OfAFile_FailsWithTheFileCodeAndKeepsTheFile()
	{
		using var temp = new TemporaryFolder();
		(string path, _) = await FileAsync(temp, "content");

		FileDeleteResult result = await FileDeleter.DeleteDirectoryAsync(path, TestContext.CancellationToken);

		Assert.AreEqual(FileDeleteOutcome.DeleteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.NotDirectory, result.Failure!.Code);
		Assert.IsTrue(File.Exists(path));
	}

	[TestMethod]
	public async Task DeleteDirectoryAsync_WithACanceledToken_ReportsCanceledAndKeepsTheDirectory()
	{
		using var temp = new TemporaryFolder();

		FileDeleteResult result = await FileDeleter.DeleteDirectoryAsync(temp.Path, new CancellationToken(canceled: true));

		Assert.AreEqual(FileDeleteOutcome.Canceled, result.Outcome);
		Assert.IsTrue(Directory.Exists(temp.Path));
	}
}
