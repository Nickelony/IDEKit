using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Nickelony.Toolkit.AtomicFiles.Tests;

/// <summary>
/// Covers the atomic writer: that the destination never holds a partial file, that a write which fails
/// before the publish leaves the old file whole, and that the new content is never lost.
/// </summary>
[TestClass]
public sealed class AtomicFileWriterTests
{
	private const int SharingViolation = unchecked((int)0x80070020);
	private const int UnableToMoveReplacement = unchecked((int)0x80070498);
	private const int UnableToMoveReplacement2 = unchecked((int)0x80070499);
	private const int GenericIOFailure = unchecked((int)0x80131620);

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private async Task<string> CreateFileAsync(TemporaryFolder temp, string text)
	{
		string path = temp.GetFilePath("destination.txt");
		await File.WriteAllTextAsync(path, text, Token);

		return path;
	}

	private static string[] StagedFiles(TemporaryFolder temp) => Directory.GetFiles(temp.Path, "*.tmp");

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task WriteAsync_ReportsTheTimeOfTheContentThatItWrote_AlsoWhenAnotherProgramWritesRightAfterThePublish(bool exists)
	{
		using var temp = new TemporaryFolder();
		string destination = exists ? await CreateFileAsync(temp, "original") : temp.GetFilePath("destination.txt");
		DateTime staged = default;

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				ReplaceFile = (stagedPath, target, backupPath) =>
				{
					staged = File.GetLastWriteTimeUtc(stagedPath);
					AtomicFilePrimitives.Default.ReplaceFile(stagedPath, target, backupPath);
					File.SetLastWriteTimeUtc(target, DateTime.UnixEpoch);
				},

				MoveFile = (stagedPath, target) =>
				{
					staged = File.GetLastWriteTimeUtc(stagedPath);
					AtomicFilePrimitives.Default.MoveFile(stagedPath, target);
					File.SetLastWriteTimeUtc(target, DateTime.UnixEpoch);
				},
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "content"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(staged, result.LastWriteTimeUtc);
	}

	[TestMethod]
	public async Task WriteAsync_OfANewFile_CreatesItWithTheContent()
	{
		using var temp = new TemporaryFolder();
		string destination = temp.GetFilePath("created.txt");

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(destination, "created"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.IsNull(result.Exception);
		Assert.AreEqual("created", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_OverAnExistingFile_ReplacesItWithTheCompleteContent()
	{
		using var temp = new TemporaryFolder();

		string destination = await CreateFileAsync(temp, "original");
		byte[] content = Encoding.UTF8.GetBytes(new string('x', 200_000));

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(destination, content, cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		byte[] written = await File.ReadAllBytesAsync(destination, Token);

		Assert.IsTrue(content.AsSpan().SequenceEqual(written));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_WithEmptyContent_LeavesAnEmptyFile()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(destination, ReadOnlyMemory<byte>.Empty, cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(0, new FileInfo(destination).Length);
	}

	[TestMethod]
	public async Task WriteAsync_PublishesOnlyAfterTheCompleteContentIsStaged()
	{
		using var temp = new TemporaryFolder();

		string destination = await CreateFileAsync(temp, "original");
		byte[] content = Encoding.UTF8.GetBytes(new string('x', 200_000));
		byte[]? stagedAtPublish = null;
		string? destinationAtPublish = null;

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				ReplaceFile = (staged, target, _) =>
				{
					stagedAtPublish = File.ReadAllBytes(staged);
					destinationAtPublish = File.ReadAllText(target);

					File.Replace(staged, target, null);
				},
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, content, cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.IsTrue(content.AsSpan().SequenceEqual(stagedAtPublish), "The staged file held the complete content when it was published.");
		Assert.AreEqual("original", destinationAtPublish, "The destination held the original until the publish.");
	}

	[TestMethod]
	public async Task WriteAsync_WhenTheCheckBeforeThePublishThrows_FailsAndLeavesTheOldFileWhole()
	{
		using var temp = new TemporaryFolder();

		string destination = await CreateFileAsync(temp, "original");
		int publishes = 0;

		var writer = new AtomicFileWriter(new AtomicFilePrimitives { ReplaceFile = (_, _, _) => publishes++ });
		var options = new AtomicWriteOptions { CheckPreconditionAsync = _ => throw new IOException("The destination cannot be read.", GenericIOFailure) };

		AtomicWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options,
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<IOException>(result.Exception);
		Assert.AreEqual(0, publishes);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_WhenThePreconditionDeclines_RejectsWithoutPublishing()
	{
		using var temp = new TemporaryFolder();

		string destination = await CreateFileAsync(temp, "original");
		int publishes = 0;

		var writer = new AtomicFileWriter(new AtomicFilePrimitives { ReplaceFile = (_, _, _) => publishes++ });
		var options = new AtomicWriteOptions { CheckPreconditionAsync = _ => Task.FromResult(false) };

		AtomicWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options,
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Rejected, result.Outcome);
		Assert.AreEqual(0, publishes);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_RunsAPassingPreconditionOnceTheContentIsStaged()
	{
		using var temp = new TemporaryFolder();

		string destination = await CreateFileAsync(temp, "original");

		int checks = 0;
		int stagedFilesAtCheck = -1;

		var options = new AtomicWriteOptions
		{
			CheckPreconditionAsync = _ =>
			{
				checks++;
				stagedFilesAtCheck = StagedFiles(temp).Length;

				return Task.FromResult(true);
			},
		};

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options,
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(1, checks);
		Assert.AreEqual(1, stagedFilesAtCheck, "The precondition ran once the content was staged.");
	}

	[TestMethod]
	public async Task WriteAsync_IntoAMissingDirectory_FailsAndStagesNothing()
	{
		using var temp = new TemporaryFolder();
		string destination = Path.Combine(temp.Path, "missing", "destination.txt");

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(destination, "content"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<DirectoryNotFoundException>(result.Exception);
		Assert.IsFalse(Directory.Exists(Path.Combine(temp.Path, "missing")));
	}

	[TestMethod]
	public async Task WriteAsync_WhenThePublishFails_ReportsAnUnknownStateAndKeepsTheOldFile()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives { ReplaceFile = (_, _, _) => throw new IOException("The disk is full.", GenericIOFailure) }
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.PublishStateUnknown, result.Outcome);
		Assert.AreEqual("The disk is full.", result.Exception!.Message);
		Assert.IsNull(result.StagedFilePath);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_WhenAccessIsDenied_FailsAndKeepsTheOldFile()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives { ReplaceFile = (_, _, _) => throw new UnauthorizedAccessException("The destination is read-only.") }
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<UnauthorizedAccessException>(result.Exception);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task WriteAsync_OnWindows_ToAReadOnlyDestination_FailsWithAccessDeniedAndKeepsTheOldFile()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		File.SetAttributes(destination, FileAttributes.ReadOnly);

		try
		{
			AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

			Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
			Assert.IsInstanceOfType<UnauthorizedAccessException>(result.Exception);
			Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
			Assert.IsEmpty(StagedFiles(temp));
		}
		finally
		{
			File.SetAttributes(destination, FileAttributes.Normal);
		}
	}

	[TestMethod]
	public async Task WriteAsync_ToASymbolicLink_WritesTheTargetAndKeepsTheLink()
	{
		using var temp = new TemporaryFolder();

		string target = temp.GetFilePath("target.txt");
		string link = temp.GetFilePath("link.txt");

		await File.WriteAllTextAsync(target, "original", Token);
		CreateFileLinkOrSkip(link, target);

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(link, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.IsNotNull(new FileInfo(link).LinkTarget, "The link stays a link.");
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(target, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_ToALinkInAnotherDirectory_StagesBesideTheTarget()
	{
		using var temp = new TemporaryFolder();

		string targetFolderPath = Directory.CreateDirectory(temp.GetFilePath("elsewhere")).FullName;
		string linkDirectory = Directory.CreateDirectory(temp.GetFilePath("here")).FullName;
		string target = Path.Combine(targetFolderPath, "target.txt");
		string link = Path.Combine(linkDirectory, "link.txt");
		string staged = string.Empty;

		await File.WriteAllTextAsync(target, "original", Token);
		CreateFileLinkOrSkip(link, target);

		var primitives = new AtomicFilePrimitives
		{
			ReplaceFile = (stagedPath, destination, backup) =>
			{
				staged = stagedPath;
				AtomicFilePrimitives.Default.ReplaceFile(stagedPath, destination, backup);
			},
		};

		AtomicWriteResult result = await new AtomicFileWriter(primitives).WriteAsync(link, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(targetFolderPath, Path.GetDirectoryName(staged));
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(target, Token));
		Assert.IsNotNull(new FileInfo(link).LinkTarget);
	}

	[TestMethod]
	public async Task WriteAsync_ToALinkWithARelativeTarget_ReplacesTheTargetAndKeepsTheLink()
	{
		using var temp = new TemporaryFolder();

		string targetFolderPath = Directory.CreateDirectory(temp.GetFilePath("elsewhere")).FullName;
		string linkDirectory = Directory.CreateDirectory(temp.GetFilePath("here")).FullName;
		string target = Path.Combine(targetFolderPath, "target.txt");
		string link = Path.Combine(linkDirectory, "link.txt");

		await File.WriteAllTextAsync(target, "original", Token);
		CreateFileLinkOrSkip(link, Path.Combine("..", "elsewhere", "target.txt"));

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(link, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(target, Token));
		Assert.AreEqual(Path.Combine("..", "elsewhere", "target.txt"), new FileInfo(link).LinkTarget, "The link keeps its relative target.");
		Assert.IsEmpty(Directory.GetFiles(linkDirectory, "*.tmp"), "Nothing is staged beside the link.");
		Assert.IsEmpty(Directory.GetFiles(targetFolderPath, "*.tmp"));
	}

	[TestMethod]
	public async Task WriteAsync_ToALinkWhoseTargetIsAbsent_CreatesTheTargetAndKeepsTheLink()
	{
		using var temp = new TemporaryFolder();

		string target = temp.GetFilePath("missing.txt");
		string link = temp.GetFilePath("link.txt");

		CreateFileLinkOrSkip(link, target);

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(link, "created"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.IsNotNull(new FileInfo(link).LinkTarget);
		Assert.AreEqual("created", await File.ReadAllTextAsync(target, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_ToALinkWhoseTargetIsAbsent_InReplaceExistingMode_FailsWithoutCreatingTheTarget()
	{
		using var temp = new TemporaryFolder();

		string target = temp.GetFilePath("missing.txt");
		string link = temp.GetFilePath("link.txt");

		CreateFileLinkOrSkip(link, target);

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(
			destinationPath: link,
			content: "created"u8.ToArray(),
			options: new AtomicWriteOptions { Mode = AtomicWriteMode.ReplaceExisting },
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.IsFalse(File.Exists(target));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_ToALinkLoop_FailsAndStagesNothing()
	{
		using var temp = new TemporaryFolder();

		string first = temp.GetFilePath("first.txt");
		string second = temp.GetFilePath("second.txt");

		CreateFileLinkOrSkip(first, second);
		CreateFileLinkOrSkip(second, first);

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(first, "content"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<IOException>(result.Exception);
		Assert.IsEmpty(StagedFiles(temp));
		Assert.IsNotNull(new FileInfo(first).LinkTarget);
		Assert.IsNotNull(new FileInfo(second).LinkTarget);
	}

	private static void CreateFileLinkOrSkip(string link, string target)
	{
		try
		{
			File.CreateSymbolicLink(link, target);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
		{
			Assert.Inconclusive($"The session may not create a symbolic link: {exception.Message}");
		}
	}

	[TestMethod]
	public async Task WriteAsync_WhenThePublishThrowsAnUnclassifiedException_PropagatesItAndStagesNothing()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives { ReplaceFile = (_, _, _) => throw new InvalidOperationException("The seam failed.") }
		);

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token)
		);

		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_OfANewFileWhoseMoveFails_ReportsAnUnknownStateAndStagesNothing()
	{
		using var temp = new TemporaryFolder();
		string destination = temp.GetFilePath("new.txt");

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives { MoveFile = (_, _) => throw new IOException("The volume is gone.", GenericIOFailure) }
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "content"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.PublishStateUnknown, result.Outcome);
		Assert.IsNull(result.StagedFilePath);
		Assert.IsFalse(File.Exists(destination));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_WhenEveryPublishMeetsASharingViolation_RetriesAndFailsWithTheOldFile()
	{
		using var temp = new TemporaryFolder();

		string destination = await CreateFileAsync(temp, "original");
		int attempts = 0;

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				ReplaceFile = (_, _, _) =>
				{
					attempts++;
					throw new IOException("The destination is in use.", SharingViolation);
				},
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.IsGreaterThan(1, attempts, "A sharing violation is retried.");
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_WhenASharingViolationClears_PublishesOnTheRetry()
	{
		using var temp = new TemporaryFolder();

		string destination = await CreateFileAsync(temp, "original");
		int attempts = 0;

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				ReplaceFile = (staged, target, _) =>
				{
					if (attempts++ == 0)
						throw new IOException("The destination is in use.", SharingViolation);

					File.Replace(staged, target, null);
				},
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(2, attempts);
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(destination, Token));
	}

	[TestMethod]
	public async Task WriteAsync_WhenThePreconditionThrowsAnIOExceptionBeforeARetry_FailsWithTheOldFile()
	{
		using var temp = new TemporaryFolder();

		string destination = await CreateFileAsync(temp, "original");
		int checks = 0;

		var thrown = new IOException("The record of the destination could not be read.");

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives { ReplaceFile = (_, _, _) => throw new IOException("The destination is in use.", SharingViolation) }
		);

		var options = new AtomicWriteOptions { CheckPreconditionAsync = _ => checks++ == 0 ? Task.FromResult(true) : throw thrown };

		AtomicWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options,
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.AreSame(thrown, result.Exception);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_AfterASharingViolation_ChecksThePreconditionBeforeTheRetry()
	{
		using var temp = new TemporaryFolder();

		string destination = await CreateFileAsync(temp, "original");

		int attempts = 0;
		int checks = 0;

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				ReplaceFile = (_, _, _) =>
				{
					attempts++;
					throw new IOException("The destination is in use.", SharingViolation);
				},
			}
		);

		var options = new AtomicWriteOptions { CheckPreconditionAsync = _ => Task.FromResult(checks++ == 0) };

		AtomicWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options,
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Rejected, result.Outcome);
		Assert.AreEqual(1, attempts, "The declined precondition stopped the retry.");
		Assert.AreEqual(2, checks);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_WithACanceledToken_ReportsCanceledAndLeavesTheOriginal()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(
			destination,
			"replacement"u8.ToArray(),
			cancellationToken: new CancellationToken(canceled: true)
		);

		Assert.AreEqual(AtomicWriteOutcome.Canceled, result.Outcome);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_WhenTheTokenIsCanceledAfterStaging_ReportsCanceledAndRemovesTheStagedFile()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");
		using var source = new CancellationTokenSource();

		var options = new AtomicWriteOptions
		{
			CheckPreconditionAsync = _ =>
			{
				source.Cancel();
				return Task.FromResult(true);
			},
		};

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options,
			cancellationToken: source.Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Canceled, result.Outcome);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_WhenThePreconditionThrowsACancellationOfItsOwn_PropagatesAndRemovesTheStagedFile()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");
		using var own = new CancellationTokenSource();

		own.Cancel();

		var options = new AtomicWriteOptions { CheckPreconditionAsync = _ => throw new OperationCanceledException(own.Token) };

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () =>
			await new AtomicFileWriter().WriteAsync(
				destinationPath: destination,
				content: "replacement"u8.ToArray(),
				options,
				cancellationToken: Token
			)
		);

		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_WhenAReplaceLeavesTheDestinationFreeAndTheContentInTheStagedFile_MovesTheContentIntoPlace()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				ReplaceFile = (_, target, _) =>
				{
					File.Delete(target);
					throw new IOException("The replacement could not be moved.", UnableToMoveReplacement);
				},
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_WhenTheContentCannotBeMovedIntoPlace_KeepsTheStagedFileAsTheOnlyCopy()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");
		var moveFailure = new IOException("The destination is locked.", GenericIOFailure);

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				ReplaceFile = (_, target, _) =>
				{
					File.Delete(target);
					throw new IOException("The replacement could not be moved.", UnableToMoveReplacement);
				},

				MoveFile = (_, _) => throw moveFailure,
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.PublishStateUnknown, result.Outcome);
		Assert.IsFalse(File.Exists(destination));

		string kept = StagedFiles(temp).Single();

		Assert.AreEqual(kept, result.StagedFilePath);
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(kept, Token));

		var aggregate = (AggregateException)result.Exception!;

		Assert.AreSame(moveFailure, aggregate.InnerExceptions[1]);
	}

	[TestMethod]
	public async Task WriteAsync_WhenAnotherWriterTakesTheFreedDestination_KeepsItsFileAndRemovesTheStagedFile()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				ReplaceFile = (_, target, _) =>
				{
					File.Delete(target);
					throw new IOException("The replacement could not be moved.", UnableToMoveReplacement);
				},

				MoveFile = (_, target) =>
				{
					File.WriteAllText(target, "someone else's");
					throw new IOException("The destination exists.", GenericIOFailure);
				},
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.PublishStateUnknown, result.Outcome);
		Assert.IsNull(result.StagedFilePath);
		Assert.AreEqual("someone else's", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_WhenTheMoveFindsTheDestinationOccupied_RemovesTheStagedFileEvenWhenTheProbeSeesTheNameFree()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "another writer's complete content");

		int destinationProbes = 0;

		// The first probe picks the replace. The later probes land while another writer's replace holds the name absent for a moment, as the
		// concurrent saves of one sidecar produce, so only the error of the move says that the destination is occupied.
		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				FileExists = path => path == destination ? ++destinationProbes == 1 : File.Exists(path),
				ReplaceFile = (_, _, _) => throw new IOException("The replacement could not be moved.", UnableToMoveReplacement),
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.PublishStateUnknown, result.Outcome);
		Assert.IsNull(result.StagedFilePath);
		Assert.AreEqual("another writer's complete content", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_WhenTheMoveIsRefusedWhileTheDestinationStaysFree_RetriesAndMovesTheContentIntoPlace()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		int moves = 0;

		// A name that a delete holds pending answers access denied until the last handle closes, and a probe reports it absent.
		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				ReplaceFile = (_, target, _) =>
				{
					File.Delete(target);
					throw new IOException("The replacement could not be moved.", UnableToMoveReplacement);
				},

				MoveFile = (staged, target) =>
				{
					if (++moves < 3)
						throw new UnauthorizedAccessException("The name is pending deletion.");

					AtomicFilePrimitives.Default.MoveFile(staged, target);
				},
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(3, moves);
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	// A Windows replace that fails after it set the old file aside, as ERROR_UNABLE_TO_MOVE_REPLACEMENT_2 reports: the old file waits at the
	// backup path, the destination name is free, and the staged file is untouched.
	private static void SetTheOldFileAsideAndFail(string staged, string target, string backup)
	{
		File.Move(target, backup);
		throw new IOException("The replacement could not be moved.", UnableToMoveReplacement2);
	}

	private static string[] FilesBeside(string destination) => Directory.GetFiles(Path.GetDirectoryName(destination)!);

	private static void AssertOnlyTheDestinationBeside(string destination)
	{
		string[] names = [.. FilesBeside(destination).Select(Path.GetFileName)!];

		Assert.HasCount(1, names, string.Join(", ", names));
		Assert.AreEqual(Path.GetFileName(destination), names[0]);
	}

	[TestMethod]
	public async Task WriteAsync_WhenTheReplaceSetsTheOldFileAsideAndTheMoveIntoPlaceSucceeds_RemovesTheOldFile()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		var writer = new AtomicFileWriter(new AtomicFilePrimitives { ReplaceFile = SetTheOldFileAsideAndFail });

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(destination, Token));

		AssertOnlyTheDestinationBeside(destination);
	}

	[TestMethod]
	public async Task WriteAsync_WhenAnotherWriterPublishesAfterTheReplaceSetsTheOldFileAside_RemovesTheOldFileAndTheStagedFile()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		int destinationProbes = 0;

		// The first probe picks the replace, and the later ones land while the name is free for a moment.
		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				ReplaceFile = (staged, target, backup) =>
				{
					File.Move(target, backup);
					File.WriteAllText(target, "another writer's complete content");

					throw new IOException("The replacement could not be moved.", UnableToMoveReplacement2);
				},

				FileExists = path => path == destination ? ++destinationProbes == 1 : File.Exists(path),
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.PublishStateUnknown, result.Outcome);
		Assert.IsNull(result.StagedFilePath);
		Assert.AreEqual("another writer's complete content", await File.ReadAllTextAsync(destination, Token));

		AssertOnlyTheDestinationBeside(destination);
	}

	[TestMethod]
	public async Task WriteAsync_WhenTheMoveIntoPlaceFailsAfterTheReplaceSetsTheOldFileAside_PutsTheOldFileBack()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");
		var moveFailure = new IOException("The staged file is locked.", GenericIOFailure);

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				ReplaceFile = SetTheOldFileAsideAndFail,

				MoveFile = (source, target) =>
				{
					if (Path.GetExtension(source) == ".tmp")
						throw moveFailure;

					AtomicFilePrimitives.Default.MoveFile(source, target);
				},
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.IsNull(result.StagedFilePath);
		Assert.AreSame(moveFailure, ((AggregateException)result.Exception!).InnerExceptions[1]);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));

		AssertOnlyTheDestinationBeside(destination);
	}

	[TestMethod]
	public async Task WriteAsync_WhenNeitherMoveSucceeds_KeepsTheStagedFileAndTheOldFile()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				ReplaceFile = SetTheOldFileAsideAndFail,
				MoveFile = (_, _) => throw new IOException("The folder is locked.", GenericIOFailure),
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.PublishStateUnknown, result.Outcome);
		Assert.IsFalse(File.Exists(destination));

		string kept = result.StagedFilePath!;
		string oldFile = FilesBeside(destination).Single(path => path != kept);

		Assert.AreEqual("replacement", await File.ReadAllTextAsync(kept, Token));
		Assert.AreEqual("original", await File.ReadAllTextAsync(oldFile, Token));
		Assert.HasCount(3, ((AggregateException)result.Exception!).InnerExceptions);
	}

	[TestMethod]
	public async Task WriteAsync_WhenTheReplaceFailsWithTheOldFileAside_LeavesNoFileBesideTheDestination()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				ReplaceFile = (staged, target, backup) =>
				{
					File.Copy(target, backup);
					throw new IOException("The destination is in use.", GenericIOFailure);
				},
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.PublishStateUnknown, result.Outcome);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));

		AssertOnlyTheDestinationBeside(destination);
	}

	[TestMethod]
	public async Task WriteAsync_OverAnExistingFile_LeavesOnlyTheDestinationInItsDirectory()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);

		AssertOnlyTheDestinationBeside(destination);
	}

	[TestMethod]
	public async Task WriteAsync_InCreateNewMode_FailsWhenAFileExistsAndLeavesItIntact()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options: new AtomicWriteOptions { Mode = AtomicWriteMode.CreateNew },
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.AreEqual("original", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_InCreateNewMode_KeepsAFileThatAppearsBeforeThePublish()
	{
		using var temp = new TemporaryFolder();
		string destination = temp.GetFilePath("created.txt");

		var options = new AtomicWriteOptions
		{
			Mode = AtomicWriteMode.CreateNew,

			CheckPreconditionAsync = async token =>
			{
				await File.WriteAllTextAsync(destination, "someone else's", token);
				return true;
			},
		};

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options,
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<IOException>(result.Exception);
		Assert.AreEqual("someone else's", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_InReplaceExistingMode_FailsWhenNoFileExistsAndCreatesNothing()
	{
		using var temp = new TemporaryFolder();
		string destination = temp.GetFilePath("missing.txt");

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options: new AtomicWriteOptions { Mode = AtomicWriteMode.ReplaceExisting },
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<FileNotFoundException>(result.Exception);
		Assert.IsFalse(File.Exists(destination));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	[DataRow(AtomicWriteMode.ReplaceOrCreate)]
	[DataRow(AtomicWriteMode.ReplaceExisting)]
	[DataRow(AtomicWriteMode.CreateNew)]
	public async Task WriteAsync_OverADirectory_FailsInEveryMode(AtomicWriteMode mode)
	{
		using var temp = new TemporaryFolder();
		string destination = temp.GetFilePath("folder");
		Directory.CreateDirectory(destination);

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(
			destinationPath: destination,
			content: "content"u8.ToArray(),
			options: new AtomicWriteOptions { Mode = mode },
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.IsTrue(Directory.Exists(destination));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_InReplaceOrCreateMode_CreatesTheFileWhenItWasDeletedAfterTheProbe()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				ReplaceFile = (_, target, _) =>
				{
					File.Delete(target);
					throw new FileNotFoundException("The destination vanished.", target);
				},
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_InReplaceOrCreateMode_ReplacesTheFileWhenItWasCreatedAfterTheProbe()
	{
		using var temp = new TemporaryFolder();

		string destination = temp.GetFilePath("raced.txt");
		int moves = 0;

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				MoveFile = (_, target) =>
				{
					moves++;
					File.WriteAllText(target, "someone else's");

					throw new IOException("The destination exists.", GenericIOFailure);
				},
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(1, moves);
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	// The probe reports the stale answer once, so the destination changed after it, and every later probe asks the file system.
	private static Func<string, bool> StaleOnFirstProbe(string destination, bool staleAnswer)
	{
		int probes = 0;
		return path => path == destination && probes++ == 0 ? staleAnswer : File.Exists(path);
	}

	[TestMethod]
	public async Task WriteAsync_InReplaceOrCreateMode_WhenTheFileAppearsAfterTheProbe_RunsThePreconditionAgainAndRejectsOnADecline()
	{
		using var temp = new TemporaryFolder();

		string destination = await CreateFileAsync(temp, "someone else's");
		int checks = 0;

		var writer = new AtomicFileWriter(new AtomicFilePrimitives { FileExists = StaleOnFirstProbe(destination, staleAnswer: false) });
		var options = new AtomicWriteOptions { CheckPreconditionAsync = _ => Task.FromResult(++checks == 1) };

		AtomicWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options,
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Rejected, result.Outcome);
		Assert.AreEqual(2, checks);
		Assert.AreEqual("someone else's", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_InReplaceOrCreateMode_WhenTheFileAppearsAfterTheProbe_ReplacesItWhileThePreconditionHolds()
	{
		using var temp = new TemporaryFolder();

		string destination = await CreateFileAsync(temp, "someone else's");
		int checks = 0;

		var writer = new AtomicFileWriter(new AtomicFilePrimitives { FileExists = StaleOnFirstProbe(destination, staleAnswer: false) });
		var options = new AtomicWriteOptions { CheckPreconditionAsync = _ => Task.FromResult(++checks > 0) };

		AtomicWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options,
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(2, checks);
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_InReplaceOrCreateMode_WhenTheFileIsDeletedAfterTheProbe_RunsThePreconditionAgainAndRejectsOnADecline()
	{
		using var temp = new TemporaryFolder();

		string destination = temp.GetFilePath("forgotten.txt");
		int checks = 0;

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				FileExists = StaleOnFirstProbe(destination, staleAnswer: true),
				ReplaceFile = (_, target, _) => throw new FileNotFoundException("The destination vanished.", target),
			}
		);

		var options = new AtomicWriteOptions { CheckPreconditionAsync = _ => Task.FromResult(++checks == 1) };

		AtomicWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options,
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Rejected, result.Outcome);
		Assert.AreEqual(2, checks);
		Assert.IsFalse(File.Exists(destination), "A write that the precondition rejected must not bring a deleted file back.");
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_InReplaceOrCreateMode_WhenTheFileIsDeletedAfterTheProbe_CreatesItWhileThePreconditionHolds()
	{
		using var temp = new TemporaryFolder();

		string destination = temp.GetFilePath("forgotten.txt");
		int checks = 0;

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				FileExists = StaleOnFirstProbe(destination, staleAnswer: true),
				ReplaceFile = (_, target, _) => throw new FileNotFoundException("The destination vanished.", target),
			}
		);

		var options = new AtomicWriteOptions { CheckPreconditionAsync = _ => Task.FromResult(++checks > 0) };

		AtomicWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options,
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(2, checks);
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(destination, Token));
	}

	[TestMethod]
	public async Task WriteAsync_InReplaceOrCreateMode_WhenTheTokenIsCanceledBeforeTheSecondPick_IsCanceled()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "someone else's");
		using var cancellation = new CancellationTokenSource();

		var writer = new AtomicFileWriter(new AtomicFilePrimitives { FileExists = StaleOnFirstProbe(destination, staleAnswer: false) });

		int checks = 0;

		var options = new AtomicWriteOptions
		{
			CheckPreconditionAsync = _ =>
			{
				if (++checks == 2)
					cancellation.Cancel();

				return Task.FromResult(true);
			},
		};

		AtomicWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options,
			cancellationToken: cancellation.Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Canceled, result.Outcome);
		Assert.AreEqual(2, checks);
		Assert.AreEqual("someone else's", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_PicksBetweenAReplaceAndAMoveWithTheFileExistsOperation()
	{
		using var temp = new TemporaryFolder();

		string destination = temp.GetFilePath("probed.txt");
		List<string> operations = [];

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				FileExists = path => path == destination,
				ReplaceFile = (_, _, _) => operations.Add("replace"),
				MoveFile = (_, _) => operations.Add("move"),
			}
		);

		await writer.WriteAsync(destination, "content"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual("replace", string.Join(",", operations));
	}

	[TestMethod]
	public async Task WriteAsync_ToAFileInTheCurrentDirectory_NeedsNoDirectoryPart()
	{
		using var temp = new TemporaryFolder();
		string previous = Directory.GetCurrentDirectory();

		try
		{
			Directory.SetCurrentDirectory(temp.Path);

			AtomicWriteResult result = await new AtomicFileWriter().WriteAsync("relative.txt", "content"u8.ToArray(), cancellationToken: Token);

			Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
			Assert.AreEqual("content", await File.ReadAllTextAsync(temp.GetFilePath("relative.txt"), Token));
		}
		finally
		{
			Directory.SetCurrentDirectory(previous);
		}
	}

	[TestMethod]
	public async Task WriteAsync_WithABlankPath_Throws()
	{
		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			new AtomicFileWriter().WriteAsync("  ", ReadOnlyMemory<byte>.Empty, cancellationToken: Token)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			new AtomicFileWriter().WriteAsync(null!, ReadOnlyMemory<byte>.Empty, cancellationToken: Token)
		);
	}

	[TestMethod]
	public void Constructor_WithNullPrimitives_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new AtomicFileWriter(null!));

	[TestMethod]
	public async Task WriteAsync_OfANewFileThatLosesTheRaceToAnotherWriter_FailsAndKeepsTheOtherFile()
	{
		using var temp = new TemporaryFolder();
		string destination = temp.GetFilePath("raced.txt");

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				MoveFile = (staged, target) =>
				{
					File.WriteAllText(target, "someone else's");
					AtomicFilePrimitives.Default.MoveFile(staged, target);
				},
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(
			destinationPath: destination,
			content: "mine"u8.ToArray(),
			options: new AtomicWriteOptions { Mode = AtomicWriteMode.CreateNew },
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<IOException>(result.Exception);
		Assert.AreEqual("someone else's", await File.ReadAllTextAsync(destination, Token));
		Assert.IsEmpty(StagedFiles(temp));
	}

	[TestMethod]
	public async Task WriteAsync_WhenTheMoveFindsADestinationThatTheProbeMissed_FailsWithoutOverwritingIt()
	{
		using var temp = new TemporaryFolder();
		string destination = temp.GetFilePath("raced.txt");

		var writer = new AtomicFileWriter(
			new AtomicFilePrimitives
			{
				FileExists = _ => false,

				MoveFile = (staged, target) =>
				{
					File.WriteAllText(target, "someone else's");
					AtomicFilePrimitives.Default.MoveFile(staged, target);
				},
			}
		);

		AtomicWriteResult result = await writer.WriteAsync(destination, "mine"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Failed, result.Outcome);
		Assert.AreEqual("someone else's", await File.ReadAllTextAsync(destination, Token));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[UnsupportedOSPlatform("windows")]
	public async Task WriteAsync_OnAUnixLikeSystem_KeepsTheModeOfTheReplacedFile()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");
		const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead;

		File.SetUnixFileMode(destination, mode);

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(destination, "replacement"u8.ToArray(), cancellationToken: Token);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(mode, File.GetUnixFileMode(destination));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[UnsupportedOSPlatform("windows")]
	public async Task WriteAsync_OnAUnixLikeSystem_NeverExposesTheContentWithAWiderModeThanTheReplacedFile()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");
		const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

		File.SetUnixFileMode(destination, mode);

		UnixFileMode[] stagedModes = await WriteAndObserveStagedModesAsync(destination, AtomicWriteMode.ReplaceExisting);

		Assert.HasCount(1, stagedModes);
		Assert.AreEqual(mode, stagedModes[0], "The staged file must be created with the mode of the destination.");
		Assert.AreEqual(mode, File.GetUnixFileMode(destination));
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(destination, Token));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[UnsupportedOSPlatform("windows")]
	public async Task WriteAsync_OnAUnixLikeSystem_StagesWithTheModeOfAnExistingDestinationInReplaceOrCreateMode()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");
		const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

		File.SetUnixFileMode(destination, mode);

		UnixFileMode[] stagedModes = await WriteAndObserveStagedModesAsync(destination, AtomicWriteMode.ReplaceOrCreate);

		Assert.HasCount(1, stagedModes);
		Assert.AreEqual(mode, stagedModes[0]);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[UnsupportedOSPlatform("windows")]
	public async Task WriteAsync_OnAUnixLikeSystem_OfAReadOnlyDestination_StagesAndReplacesIt()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");
		const UnixFileMode mode = UnixFileMode.UserRead;

		File.SetUnixFileMode(destination, mode);

		UnixFileMode[] stagedModes = await WriteAndObserveStagedModesAsync(destination, AtomicWriteMode.ReplaceExisting);

		Assert.HasCount(1, stagedModes);
		Assert.AreEqual(mode, stagedModes[0]);
		Assert.AreEqual(mode, File.GetUnixFileMode(destination));
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(destination, Token));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[SupportedOSPlatform("windows")]
	public async Task WriteAsync_OnWindows_StagesWithTheAccessControlOfTheDestinationInsteadOfThatOfItsDirectory()
	{
		using var temp = new TemporaryFolder();
		string destination = await CreateFileAsync(temp, "original");

		// The destination gets one entry for the current user and no inherited entry, which the directory of a test grants to other accounts.
		SecurityIdentifier user = WindowsIdentity.GetCurrent().User!;
		FileSecurity security = new FileInfo(destination).GetAccessControl(AccessControlSections.Access);

		security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
		security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, AccessControlType.Allow));
		new FileInfo(destination).SetAccessControl(security);

		string[] destinationRules = AccessRulesOf(destination);
		string[] stagedRules = [];

		string directory = temp.Path;

		var options = new AtomicWriteOptions
		{
			CheckPreconditionAsync = _ =>
			{
				stagedRules = AccessRulesOf(Assert.ContainsSingle(Directory.GetFiles(directory, "*.tmp")));
				return Task.FromResult(true);
			},
		};

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options,
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);
		Assert.AreSequenceEqual(destinationRules, stagedRules, "The staged file must be created with the access control of the destination.");
		Assert.AreSequenceEqual(destinationRules, AccessRulesOf(destination));
		Assert.AreEqual("replacement", await File.ReadAllTextAsync(destination, Token));
	}

	[SupportedOSPlatform("windows")]
	private static string[] AccessRulesOf(string path)
	{
		return
		[
			.. new FileInfo(path)
				.GetAccessControl(AccessControlSections.Access)
				.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
				.Cast<FileSystemAccessRule>()
				.Select(rule => $"{rule.IdentityReference.Value}|{rule.FileSystemRights}|{rule.AccessControlType}")
				.Order(StringComparer.Ordinal),
		];
	}

	// The precondition runs after the staging and before the publish, so it sees the staged file with the mode it was created with.
	[UnsupportedOSPlatform("windows")]
	private async Task<UnixFileMode[]> WriteAndObserveStagedModesAsync(string destination, AtomicWriteMode writeMode)
	{
		string directory = Path.GetDirectoryName(destination)!;
		List<UnixFileMode> stagedModes = [];

		var options = new AtomicWriteOptions
		{
			Mode = writeMode,

			CheckPreconditionAsync = _ =>
			{
				stagedModes.AddRange(Directory.GetFiles(directory, "*.tmp").Select(File.GetUnixFileMode));
				return Task.FromResult(true);
			},
		};

		AtomicWriteResult result = await new AtomicFileWriter().WriteAsync(
			destinationPath: destination,
			content: "replacement"u8.ToArray(),
			options,
			cancellationToken: Token
		);

		Assert.AreEqual(AtomicWriteOutcome.Written, result.Outcome);

		return [.. stagedModes];
	}
}
