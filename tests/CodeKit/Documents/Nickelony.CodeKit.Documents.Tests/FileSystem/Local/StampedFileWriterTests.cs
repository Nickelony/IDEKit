using System.Text;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using static Nickelony.CodeKit.Documents.Tests.FileSystemTestHelpers;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the stamp-checked writer directly: that a destination never holds a partial file, that a failed write
/// keeps the original, that a changed destination is reported as a conflict, and that the new content is never lost.
/// </summary>
[TestClass]
public sealed class StampedFileWriterTests
{
	public required TestContext TestContext { get; set; }

	private static async Task<(string Path, FileStamp Stamp)> OriginalAsync(TemporaryFolder temp, string text, CancellationToken cancellationToken)
	{
		string path = Path.Combine(temp.Path, "destination.txt");
		await File.WriteAllTextAsync(path, text, cancellationToken);

		return (path, await FileStampReader.CaptureAsync(path, cancellationToken));
	}

	[TestMethod]
	public async Task WriteAsync_PublishesOnlyAfterTheCompleteContentIsStaged()
	{
		using var temp = new TemporaryFolder();
		(string destination, FileStamp expected) = await OriginalAsync(temp, "original", TestContext.CancellationToken);

		byte[] content = Encoding.UTF8.GetBytes(new string('x', 200_000));
		byte[]? stagedAtPublish = null;
		string? destinationAtPublish = null;

		var writer = new StampedFileWriter(
			Primitives(
				replace: (staged, target, _) =>
				{
					stagedAtPublish = File.ReadAllBytes(staged);
					destinationAtPublish = File.ReadAllText(target);

					File.Replace(staged, target, null);
				}
			)
		);

		FileWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content,
			expectedStamp: expected,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(FileWriteOutcome.Replaced, result.Outcome);
		Assert.IsTrue(content.AsSpan().SequenceEqual(stagedAtPublish), "The temporary file held the complete content when it was published.");
		Assert.AreEqual("original", destinationAtPublish, "The destination held the original until the publish.");
		Assert.IsTrue(content.AsSpan().SequenceEqual(File.ReadAllBytes(destination)));
		Assert.AreEqual(HashOf(content), result.ObservedOnDiskStamp!.Value.ContentHash);
		Assert.IsEmpty(Directory.GetFiles(temp.Path, "*.tmp"));
	}

	[TestMethod]
	public async Task WriteAsync_OfANewFile_PublishesTheCompleteContent()
	{
		using var temp = new TemporaryFolder();
		string destination = Path.Combine(temp.Path, "created.txt");

		var writer = new StampedFileWriter(Primitives());

		FileWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "created"u8.ToArray(),
			expectedStamp: FileStamp.Missing,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(FileWriteOutcome.Replaced, result.Outcome);
		Assert.AreEqual("created", await File.ReadAllTextAsync(destination, TestContext.CancellationToken));
		Assert.IsEmpty(Directory.GetFiles(temp.Path, "*.tmp"));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task WriteAsync_AfterAnotherProgramWroteRightAfterThePublish_ReportsAConflictAtTheNextWrite(bool exists)
	{
		using var temp = new TemporaryFolder();
		(string destination, FileStamp expected) = await OriginalAsync(temp, "first", TestContext.CancellationToken);

		if (!exists)
		{
			File.Delete(destination);
			expected = FileStamp.Missing;
		}

		var writer = new StampedFileWriter(
			Primitives(
				replace: (staged, target, _) =>
				{
					File.Replace(staged, target, null);
					WriteLater(target, "newer");
				},

				moveFile: (staged, target) =>
				{
					File.Move(staged, target, overwrite: false);
					WriteLater(target, "newer");
				}
			)
		);

		FileWriteResult first = await writer.WriteAsync(destination, "older"u8.ToArray(), expected, TestContext.CancellationToken);
		FileWriteResult second = await writer.WriteAsync(destination, "third"u8.ToArray(), first.ObservedOnDiskStamp!.Value, TestContext.CancellationToken);

		Assert.AreEqual(FileWriteOutcome.Replaced, first.Outcome);
		Assert.AreEqual(FileWriteOutcome.ExternalFileConflict, second.Outcome);
		Assert.AreEqual("newer", await File.ReadAllTextAsync(destination, TestContext.CancellationToken));

		// The time is set forward, because two writes in one tick of the clock of the file system have the same one.
		static void WriteLater(string path, string text)
		{
			DateTime written = File.GetLastWriteTimeUtc(path);

			File.WriteAllText(path, text);
			File.SetLastWriteTimeUtc(path, written.AddSeconds(1));
		}
	}

	[TestMethod]
	public async Task WriteAsync_WhenThePublishGivesTheFileANewTime_ReportsTheNewTime()
	{
		using var temp = new TemporaryFolder();
		(string destination, FileStamp expected) = await OriginalAsync(temp, "first", TestContext.CancellationToken);
		DateTime published = DateTime.UnixEpoch.AddYears(40);

		var writer = new StampedFileWriter(
			Primitives(
				replace: (staged, target, _) =>
				{
					File.Replace(staged, target, null);
					File.SetLastWriteTimeUtc(target, published);
				}
			)
		);

		FileWriteResult result = await writer.WriteAsync(destination, "second"u8.ToArray(), expected, TestContext.CancellationToken);

		Assert.AreEqual(FileWriteOutcome.Replaced, result.Outcome);
		Assert.AreEqual(await FileStampReader.CaptureAsync(destination, TestContext.CancellationToken), result.ObservedOnDiskStamp);
	}

	[TestMethod]
	public async Task WriteAsync_WhenThePublishFails_KeepsTheOriginalAndRemovesTheTemporaryFile()
	{
		using var temp = new TemporaryFolder();
		(string destination, FileStamp expected) = await OriginalAsync(temp, "original", TestContext.CancellationToken);

		var writer = new StampedFileWriter(Primitives(replace: (_, _, _) => throw new IOException("The disk is full.", GenericIOFailure)));

		FileWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			expectedStamp: expected,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(FileWriteOutcome.WriteFailed, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.WriteFailed, result.Failure!.Code);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, TestContext.CancellationToken));
		Assert.IsEmpty(Directory.GetFiles(temp.Path, "*.tmp"));
	}

	[TestMethod]
	public async Task WriteAsync_WithACanceledToken_ReportsCanceledAndLeavesTheOriginal()
	{
		using var temp = new TemporaryFolder();
		(string destination, FileStamp expected) = await OriginalAsync(temp, "original", TestContext.CancellationToken);

		var writer = new StampedFileWriter(Primitives());

		FileWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			expectedStamp: expected,
			cancellationToken: new CancellationToken(canceled: true)
		);

		Assert.AreEqual(FileWriteOutcome.Canceled, result.Outcome);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, TestContext.CancellationToken));
		Assert.IsEmpty(Directory.GetFiles(temp.Path, "*.tmp"));
	}

	[TestMethod]
	public async Task WriteAsync_WhenAReplaceLeavesTheDestinationFreeAndTheContentInTheTemporaryFile_MovesTheContentIntoPlace()
	{
		using var temp = new TemporaryFolder();
		(string destination, FileStamp expected) = await OriginalAsync(temp, "original", TestContext.CancellationToken);

		var writer = new StampedFileWriter(
			Primitives(
				replace: (_, target, _) =>
				{
					File.Delete(target);
					throw new IOException("The replacement could not be moved.", UnableToMoveReplacement);
				}
			)
		);

		FileWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			expectedStamp: expected,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(FileWriteOutcome.Replaced, result.Outcome);
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(destination, TestContext.CancellationToken));
		Assert.IsEmpty(Directory.GetFiles(temp.Path, "*.tmp"));
	}

	[TestMethod]
	public async Task WriteAsync_WhenTheContentCannotBeMovedIntoPlace_KeepsTheTemporaryFileAsTheOnlyCopy()
	{
		using var temp = new TemporaryFolder();
		(string destination, FileStamp expected) = await OriginalAsync(temp, "original", TestContext.CancellationToken);

		var writer = new StampedFileWriter(
			Primitives(
				replace: (_, target, _) =>
				{
					File.Delete(target);
					throw new IOException("The replacement could not be moved.", UnableToMoveReplacement);
				},

				moveFile: (_, _) => throw new IOException("The destination is locked.", GenericIOFailure)
			)
		);

		FileWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			expectedStamp: expected,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(FileWriteOutcome.ReplacementStateUnknown, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.ReplacementStateUnknown, result.Failure!.Code);
		Assert.IsFalse(File.Exists(destination));

		string kept = Directory.GetFiles(temp.Path, "*.tmp").Single();

		Assert.AreEqual("replacement", await File.ReadAllTextAsync(kept, TestContext.CancellationToken));
		Assert.Contains(kept, result.Failure.Message);
	}

	[TestMethod]
	public async Task WriteAsync_AgainstAChangedDestination_ReportsAConflictWithoutPublishing()
	{
		using var temp = new TemporaryFolder();
		(string destination, FileStamp expected) = await OriginalAsync(temp, "original", TestContext.CancellationToken);
		await File.WriteAllTextAsync(destination, "changed by someone else", TestContext.CancellationToken);
		int publishes = 0;

		var writer = new StampedFileWriter(Primitives(replace: (_, _, _) => publishes++));

		FileWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			expectedStamp: expected,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(FileWriteOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(await FileStampReader.CaptureAsync(destination, TestContext.CancellationToken), result.ObservedOnDiskStamp);
		Assert.AreEqual(0, publishes);
		Assert.AreEqual("changed by someone else", await File.ReadAllTextAsync(destination, TestContext.CancellationToken));
		Assert.IsEmpty(Directory.GetFiles(temp.Path, "*.tmp"));
	}
}
