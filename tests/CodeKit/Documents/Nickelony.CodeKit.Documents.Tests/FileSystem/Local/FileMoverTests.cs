using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Documents.Tests.FileSystemTestHelpers;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the mover directly: the stamp it reports, the intermediate path of a case-only move, and what a failed move
/// leaves behind.
/// </summary>
[TestClass]
public sealed class FileMoverTests
{
	public required TestContext TestContext { get; set; }

	private static PolicyMover CaseSensitiveMover(FileSystemPrimitives? primitives = null) =>
		new(new FileMover(primitives ?? Primitives()), new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive }.Comparer);

	private static PolicyMover CaseInsensitiveMover(FileSystemPrimitives? primitives = null)
	{
		return new(
			new FileMover(primitives ?? Primitives()),
			new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive }.Comparer
		);
	}

	private async Task<(string Path, FileStamp Stamp)> FileAsync(TemporaryFolder temp, string name, string text)
	{
		string path = Path.Combine(temp.Path, name);
		await File.WriteAllTextAsync(path, text, TestContext.CancellationToken);

		return (path, await FileStampReader.CaptureAsync(path, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task MoveAsync_ReportsTheContentHashOfTheSourceAndTheLengthAndWriteTimeOfTheDestination()
	{
		using var temp = new TemporaryFolder();
		(string source, FileStamp expected) = await FileAsync(temp, "source.txt", "content");

		string destination = Path.Combine(temp.Path, "destination.txt");
		DateTime rewritten = new(year: 2001, month: 2, day: 3, hour: 4, minute: 5, second: 6, kind: DateTimeKind.Utc);

		// A move across volumes copies the file, so the destination gets a write time of its own.
		PolicyMover mover = CaseSensitiveMover(
			Primitives(
				moveFile: (from, to) =>
				{
					File.Move(from, to, overwrite: false);
					File.SetLastWriteTimeUtc(to, rewritten);
				}
			)
		);

		FileMoveResult result = await mover.MoveAsync(
			sourcePath: source,
			destinationPath: destination,
			expectedSourceStamp: expected,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(FileMoveOutcome.Moved, result.Outcome);

		FileStamp reported = result.ObservedOnDiskStamp!.Value;

		Assert.AreEqual(expected.ContentHash, reported.ContentHash);
		Assert.AreEqual(rewritten, reported.LastWriteTimeUtc);
		Assert.AreEqual(new FileInfo(destination).Length, reported.Length);
		Assert.IsTrue(reported.Exists);
	}

	[TestMethod]
	public async Task MoveAsync_ToAnotherName_MovesDirectlyWhateverThePolicy()
	{
		using var temp = new TemporaryFolder();
		(string source, FileStamp expected) = await FileAsync(temp, "a.txt", "content");

		string destination = Path.Combine(temp.Path, "b.txt");
		List<(string From, string To)> moves = [];

		PolicyMover mover = CaseInsensitiveMover(
			Primitives(
				moveFile: (from, to) =>
				{
					moves.Add((from, to));
					File.Move(from, to, overwrite: false);
				}
			)
		);

		FileMoveResult result = await mover.MoveAsync(
			sourcePath: source,
			destinationPath: destination,
			expectedSourceStamp: expected,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(FileMoveOutcome.Moved, result.Outcome);
		Assert.AreSequenceEqual([(source, destination)], moves);
	}

	[TestMethod]
	public async Task MoveAsync_OfACaseOnlyRenameOnACaseInsensitiveTarget_GoesThroughAnIntermediatePath()
	{
		using var temp = new TemporaryFolder();
		(string source, FileStamp expected) = await FileAsync(temp, "Script.lua", "content");

		string destination = Path.Combine(temp.Path, "script.lua");
		List<(string From, string To)> moves = [];

		PolicyMover mover = CaseInsensitiveMover(
			Primitives(
				moveFile: (from, to) =>
				{
					moves.Add((from, to));
					File.Move(from, to, overwrite: false);
				}
			)
		);

		FileMoveResult result = await mover.MoveAsync(
			sourcePath: source,
			destinationPath: destination,
			expectedSourceStamp: expected,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(FileMoveOutcome.Moved, result.Outcome);
		Assert.HasCount(2, moves);
		Assert.AreEqual(source, moves[0].From);
		Assert.StartsWith(source + ".", moves[0].To);
		Assert.EndsWith(".rename", moves[0].To);
		Assert.AreEqual((moves[0].To, destination), moves[1]);

		string moved = Directory.GetFiles(temp.Path).Single();

		Assert.AreEqual("script.lua", Path.GetFileName(moved));
		Assert.AreEqual("content", await File.ReadAllTextAsync(moved, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task MoveAsync_OfACaseOnlyRenameWithRealPrimitives_EndsWithTheRequestedSpelling()
	{
		using var temp = new TemporaryFolder();

		(string source, FileStamp expected) = await FileAsync(temp, "Notes.txt", "content");
		string destination = Path.Combine(temp.Path, "notes.txt");

		FileMoveResult result = await CaseInsensitiveMover()
			.MoveAsync(
				sourcePath: source,
				destinationPath: destination,
				expectedSourceStamp: expected,
				cancellationToken: TestContext.CancellationToken
			);

		Assert.AreEqual(FileMoveOutcome.Moved, result.Outcome);
		Assert.AreEqual("notes.txt", Path.GetFileName(Directory.GetFiles(temp.Path).Single()));
	}

	[TestMethod]
	public async Task MoveAsync_WhenTheCaseOnlyMoveFailsAfterTheIntermediatePath_RestoresTheSource()
	{
		using var temp = new TemporaryFolder();
		(string source, FileStamp expected) = await FileAsync(temp, "Script.lua", "content");

		string destination = Path.Combine(temp.Path, "script.lua");
		int calls = 0;

		PolicyMover mover = CaseInsensitiveMover(
			Primitives(
				moveFile: (from, to) =>
				{
					if (++calls == 2)
						throw new IOException("The destination is locked.", GenericIOFailure);

					File.Move(from, to, overwrite: false);
				}
			)
		);

		FileMoveResult result = await mover.MoveAsync(
			sourcePath: source,
			destinationPath: destination,
			expectedSourceStamp: expected,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(FileMoveOutcome.MoveFailed, result.Outcome);
		Assert.AreEqual("Script.lua", Path.GetFileName(Directory.GetFiles(temp.Path).Single()));
		Assert.AreEqual("content", await File.ReadAllTextAsync(Directory.GetFiles(temp.Path).Single(), TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task MoveAsync_WhenTheRollbackAlsoFails_ReportsAnUnknownStateAndKeepsTheFile()
	{
		using var temp = new TemporaryFolder();
		(string source, FileStamp expected) = await FileAsync(temp, "Script.lua", "content");

		string destination = Path.Combine(temp.Path, "script.lua");
		int calls = 0;

		PolicyMover mover = CaseInsensitiveMover(
			Primitives(
				moveFile: (from, to) =>
				{
					if (++calls > 1)
						throw new IOException("The move failed.", GenericIOFailure);

					File.Move(from, to, overwrite: false);
				}
			)
		);

		FileMoveResult result = await mover.MoveAsync(
			sourcePath: source,
			destinationPath: destination,
			expectedSourceStamp: expected,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(FileMoveOutcome.MoveStateUnknown, result.Outcome);
		Assert.AreEqual(DocumentOperationFailureCodes.MoveStateUnknown, result.Failure!.Code);
		Assert.IsInstanceOfType<AggregateException>(result.Failure.Exception);

		string kept = Directory.GetFiles(temp.Path).Single();

		Assert.EndsWith(".rename", kept);
		Assert.AreEqual("content", await File.ReadAllTextAsync(kept, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task MoveAsync_OfAFileThatAnotherProgramWritesRightAfterTheMove_ReportsTheStampOfTheTextThatMoved()
	{
		using var temp = new TemporaryFolder();
		(string source, FileStamp expected) = await FileAsync(temp, "source.txt", "older");
		string destination = Path.Combine(temp.Path, "destination.txt");

		PolicyMover mover = CaseSensitiveMover(
			Primitives(
				moveFile: (from, to) =>
				{
					File.Move(from, to, overwrite: false);
					File.WriteAllText(to, "newer");
				}
			)
		);

		FileMoveResult result = await mover.MoveAsync(
			sourcePath: source,
			destinationPath: destination,
			expectedSourceStamp: expected,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(FileMoveOutcome.Moved, result.Outcome);
		Assert.AreEqual(expected, result.ObservedOnDiskStamp);
	}

	[TestMethod]
	public async Task MoveAsync_ThatGivesTheFileANewTime_ReportsTheNewTime()
	{
		using var temp = new TemporaryFolder();
		(string source, FileStamp expected) = await FileAsync(temp, "source.txt", "content");
		string destination = Path.Combine(temp.Path, "destination.txt");
		DateTime moved = DateTime.UnixEpoch.AddYears(40);

		PolicyMover mover = CaseSensitiveMover(
			Primitives(
				moveFile: (from, to) =>
				{
					File.Move(from, to, overwrite: false);
					File.SetLastWriteTimeUtc(to, moved);
				}
			)
		);

		FileMoveResult result = await mover.MoveAsync(
			sourcePath: source,
			destinationPath: destination,
			expectedSourceStamp: expected,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(expected with { LastWriteTimeUtc = moved }, result.ObservedOnDiskStamp);
	}

	[TestMethod]
	public async Task MoveAsync_OfASourceThatChanged_ReportsAConflictAndMovesNothing()
	{
		using var temp = new TemporaryFolder();
		(string source, FileStamp expected) = await FileAsync(temp, "source.txt", "content");
		await File.WriteAllTextAsync(source, "changed by someone else", TestContext.CancellationToken);
		int moves = 0;

		PolicyMover mover = CaseSensitiveMover(Primitives(moveFile: (_, _) => moves++));

		FileMoveResult result = await mover.MoveAsync(
			sourcePath: source,
			destinationPath: Path.Combine(temp.Path, "destination.txt"),
			expectedSourceStamp: expected,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(FileMoveOutcome.ExternalFileConflict, result.Outcome);
		Assert.AreEqual(await FileStampReader.CaptureAsync(source, TestContext.CancellationToken), result.ObservedOnDiskStamp);
		Assert.AreEqual(0, moves);
	}

	[TestMethod]
	public async Task MoveAsync_ToAnOccupiedDestination_ReportsItAndMovesNothing()
	{
		using var temp = new TemporaryFolder();

		(string source, FileStamp expected) = await FileAsync(temp, "source.txt", "content");
		(string destination, _) = await FileAsync(temp, "destination.txt", "occupant");

		int moves = 0;

		PolicyMover mover = CaseSensitiveMover(Primitives(moveFile: (_, _) => moves++));

		FileMoveResult result = await mover.MoveAsync(
			sourcePath: source,
			destinationPath: destination,
			expectedSourceStamp: expected,
			cancellationToken: TestContext.CancellationToken
		);

		Assert.AreEqual(FileMoveOutcome.DestinationExists, result.Outcome);
		Assert.AreEqual(0, moves);
		Assert.AreEqual("occupant", await File.ReadAllTextAsync(destination, TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task MoveAsync_WithACanceledToken_ReportsCanceledAndMovesNothing()
	{
		using var temp = new TemporaryFolder();
		(string source, FileStamp expected) = await FileAsync(temp, "source.txt", "content");

		FileMoveResult result = await CaseSensitiveMover()
			.MoveAsync(
				sourcePath: source,
				destinationPath: Path.Combine(temp.Path, "destination.txt"),
				expectedSourceStamp: expected,
				cancellationToken: new CancellationToken(canceled: true)
			);

		Assert.AreEqual(FileMoveOutcome.Canceled, result.Outcome);
		Assert.IsTrue(File.Exists(source));
	}

	[TestMethod]
	public async Task MoveDirectoryAsync_MovesTheDirectory()
	{
		using var temp = new TemporaryFolder();
		string source = Directory.CreateDirectory(Path.Combine(temp.Path, "source")).FullName;
		await File.WriteAllTextAsync(Path.Combine(source, "file.txt"), "content", TestContext.CancellationToken);
		string destination = Path.Combine(temp.Path, "destination");

		FileMoveResult result = await CaseSensitiveMover().MoveDirectoryAsync(source, destination, TestContext.CancellationToken);

		Assert.AreEqual(FileMoveOutcome.Moved, result.Outcome);
		Assert.IsFalse(Directory.Exists(source));
		Assert.AreEqual("content", await File.ReadAllTextAsync(Path.Combine(destination, "file.txt"), TestContext.CancellationToken));
	}

	[TestMethod]
	public async Task MoveDirectoryAsync_OfAMissingSourceAndToAnOccupiedDestination_ReportsEachRefusal()
	{
		using var temp = new TemporaryFolder();

		string occupied = Directory.CreateDirectory(Path.Combine(temp.Path, "occupied")).FullName;
		string source = Directory.CreateDirectory(Path.Combine(temp.Path, "source")).FullName;

		FileMoveResult missing = await CaseSensitiveMover()
			.MoveDirectoryAsync(Path.Combine(temp.Path, "absent"), Path.Combine(temp.Path, "destination"), TestContext.CancellationToken);

		FileMoveResult exists = await CaseSensitiveMover().MoveDirectoryAsync(source, occupied, TestContext.CancellationToken);

		Assert.AreEqual(FileMoveOutcome.MoveFailed, missing.Outcome);
		Assert.AreEqual(FileMoveOutcome.DestinationExists, exists.Outcome);
		Assert.IsTrue(Directory.Exists(source));
	}

	[TestMethod]
	public async Task MoveDirectoryAsync_OfACaseOnlyRenameOnACaseInsensitiveTarget_GoesThroughAnIntermediatePath()
	{
		using var temp = new TemporaryFolder();

		string source = Directory.CreateDirectory(Path.Combine(temp.Path, "Folder")).FullName;
		string destination = Path.Combine(temp.Path, "folder");

		List<(string From, string To)> moves = [];

		PolicyMover mover = CaseInsensitiveMover(
			Primitives(
				moveDirectory: (from, to) =>
				{
					moves.Add((from, to));
					Directory.Move(from, to);
				}
			)
		);

		FileMoveResult result = await mover.MoveDirectoryAsync(source, destination, TestContext.CancellationToken);

		Assert.AreEqual(FileMoveOutcome.Moved, result.Outcome);
		Assert.HasCount(2, moves);
		Assert.EndsWith(".rename", moves[0].To);
		Assert.AreEqual("folder", Path.GetFileName(Directory.GetDirectories(temp.Path).Single()));
	}

	// A mover with the comparer of one policy, so a test names the case rule once and moves as it did when the mover held it.
	private sealed class PolicyMover(FileMover mover, DocumentUriComparer comparer)
	{
		internal Task<FileMoveResult> MoveAsync(
			string sourcePath,
			string destinationPath,
			FileStamp expectedSourceStamp,
			CancellationToken cancellationToken
		)
		{
			return mover.MoveAsync(sourcePath, destinationPath, expectedSourceStamp, comparer, cancellationToken);
		}

		internal Task<FileMoveResult> MoveDirectoryAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken) =>
			mover.MoveDirectoryAsync(sourcePath, destinationPath, comparer, cancellationToken);
	}
}
