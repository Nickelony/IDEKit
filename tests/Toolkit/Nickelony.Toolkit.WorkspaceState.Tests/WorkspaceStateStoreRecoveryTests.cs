using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState.Tests;

/// <summary>
/// Covers the recovery copy of a state file: a publish that removed the file and could not move the new content
/// onto it keeps the content beside the file, and every read and update of the missing file starts from it, so no later
/// save drops the entries it holds. Also covers the read of a file that another process holds for a moment.
/// </summary>
[TestClass]
public sealed class WorkspaceStateStoreRecoveryTests
{
	private const string FileName = "entries.json";

	private const int UnableToMoveReplacement = unchecked((int)0x80070498);
	private const int GenericIOFailure = unchecked((int)0x80131620);
	private const int SharingViolation = unchecked((int)0x80070020);

	private static readonly JsonTypeInfo<FakeEntriesDocument> s_typeInfo = TestEntriesSerialization.Default.FakeEntriesDocument;

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static WorkspaceStateStore Create(TemporaryDirectory temp) =>
		WorkspaceStateStore.CreateInWorkspace(temp.Path, ".state", LocalPathComparisonPolicy.ForCurrentPlatform);

	private static WorkspaceStateStore CreateWith(WorkspaceStateStore plain, AtomicFilePrimitives primitives)
	{
		return new(
			normalizedRootFolderPath: plain.RootFolderPath,
			normalizedStateFolderPath: plain.StateFolderPath,
			pathComparison: plain.PathComparison,
			primitives
		);
	}

	private static string FilePathOf(WorkspaceStateStore store) => Path.Combine(store.StateFolderPath, FileName);

	private static string RecoveryPathOf(WorkspaceStateStore store) => FilePathOf(store) + ".recovered";

	private static FakeEntriesDocument DocumentOf(params string[] keys)
	{
		FakeEntriesDocument? document = null;

		for (int index = 0; index < keys.Length; index++)
			document = FakeEntriesDocument.With(document, keys[index], index + 1);

		return document ?? new FakeEntriesDocument();
	}

	private async Task<FakeEntriesDocument> ReadDocumentAsync(WorkspaceStateStore store)
	{
		WorkspaceStateReadResult<FakeEntriesDocument> read = await store.ReadAsync(FileName, s_typeInfo, Token);

		Assert.AreEqual(WorkspaceStateReadOutcome.Read, read.Outcome, read.Exception?.Message);
		return read.Value ?? throw new InvalidOperationException("The read holds no document.");
	}

	private static string[] KeysOf(FakeEntriesDocument document) => [.. document.Entries.Keys.Order(StringComparer.Ordinal)];

	// The replace removes the state file and cannot move the replacement, and the move onto the state file fails, as when a scanner holds the
	// staged file. A move to any other name, such as the recovery name, works.
	private static AtomicFilePrimitives ReplaceThatRemovesTheFile(string filePath)
	{
		return new()
		{
			ReplaceFile = (staged, destination, backup) =>
			{
				if (destination != filePath)
				{
					AtomicFilePrimitives.Default.ReplaceFile(staged, destination, backup);
					return;
				}

				File.Delete(destination);
				throw new IOException("The replacement could not be moved.", UnableToMoveReplacement);
			},

			MoveFile = (staged, destination) =>
			{
				if (destination == filePath)
					throw new IOException("The file is held.", GenericIOFailure);

				AtomicFilePrimitives.Default.MoveFile(staged, destination);
			},
		};
	}

	private async Task<WorkspaceStateStore> UpdateThatLeavesOnlyARecoveryFileAsync(TemporaryDirectory temp)
	{
		WorkspaceStateStore plain = Create(temp);
		await plain.WriteAsync(FileName, document: DocumentOf("a", "b", "c"), typeInfo: s_typeInfo, cancellationToken: Token);

		WorkspaceStateWriteResult result = await CreateWith(plain, ReplaceThatRemovesTheFile(FilePathOf(plain)))
			.UpdateAsync(FileName, typeInfo: s_typeInfo, update: current => FakeEntriesDocument.With(current, "d", 4), cancellationToken: Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.PublishStateUnknown, result.Outcome);
		return plain;
	}

	[TestMethod]
	public async Task UpdateAsync_WhenTheReplaceRemovedTheFileAndTheMoveFails_KeepsTheContentBesideTheFileAndReportsUnknown()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore plain = Create(temp);
		await plain.WriteAsync(FileName, document: DocumentOf("a", "b", "c"), typeInfo: s_typeInfo, cancellationToken: Token);

		WorkspaceStateWriteResult result = await CreateWith(plain, ReplaceThatRemovesTheFile(FilePathOf(plain)))
			.UpdateAsync(FileName, typeInfo: s_typeInfo, update: current => FakeEntriesDocument.With(current, "d", 4), cancellationToken: Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.PublishStateUnknown, result.Outcome);
		Assert.IsNotNull(result.Exception);
		Assert.Contains(RecoveryPathOf(plain), result.Exception.Message);
		Assert.IsFalse(File.Exists(FilePathOf(plain)));
		Assert.IsEmpty(Directory.GetFiles(plain.StateFolderPath, "*.tmp"), "The staged file moved to the recovery name.");

		FakeEntriesDocument recovered =
			JsonSerializer.Deserialize(await File.ReadAllBytesAsync(RecoveryPathOf(plain), Token), s_typeInfo)
			?? throw new InvalidOperationException("The recovery file holds no document.");

		Assert.AreSequenceEqual(["a", "b", "c", "d"], KeysOf(recovered));
	}

	[TestMethod]
	public async Task UpdateAsync_WhenTheRecoveryFileIsALink_KeepsTheContentInTheStagedFileAndLeavesTheTargetAlone()
	{
		using var temp = new TemporaryDirectory();

		string target = Path.Combine(temp.Path, "target.txt");
		WorkspaceStateStore plain = Create(temp);

		await File.WriteAllTextAsync(target, "original", Token);

		await plain.WriteAsync(FileName, document: DocumentOf("a", "b", "c"), typeInfo: s_typeInfo, cancellationToken: Token);
		StateFileTestHelpers.CreateFileLinkOrSkip(RecoveryPathOf(plain), target);

		WorkspaceStateWriteResult result = await CreateWith(plain, ReplaceThatRemovesTheFile(FilePathOf(plain)))
			.UpdateAsync(FileName, typeInfo: s_typeInfo, update: current => FakeEntriesDocument.With(current, "d", 4), cancellationToken: Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.PublishStateUnknown, result.Outcome);
		Assert.IsNotNull(result.Exception);
		Assert.AreEqual("original", await File.ReadAllTextAsync(target, Token));
		Assert.HasCount(1, Directory.GetFiles(plain.StateFolderPath, "*.tmp"), "The staged file keeps the new content.");
	}

	[TestMethod]
	public async Task ReadAsync_OfAMissingFileWithARecoveryFile_ReadsTheRecoveryFile()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = await UpdateThatLeavesOnlyARecoveryFileAsync(temp);

		FakeEntriesDocument typed = await ReadDocumentAsync(store);
		WorkspaceStateReadResult<ReadOnlyMemory<byte>> bytes = await store.ReadAsync(FileName, Token);

		Assert.AreSequenceEqual(["a", "b", "c", "d"], KeysOf(typed));
		Assert.AreEqual(WorkspaceStateReadOutcome.Read, bytes.Outcome);
		Assert.AreSequenceEqual(await File.ReadAllBytesAsync(RecoveryPathOf(store), Token), bytes.Value.ToArray());
	}

	[TestMethod]
	public async Task UpdateAsync_AfterAKeptRecoveryFile_StartsFromItsEntriesPublishesTheFileAndRemovesTheRecoveryFile()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore recovering = await UpdateThatLeavesOnlyARecoveryFileAsync(temp);

		// Another instance of the store over the same folder, as another process would open it.
		WorkspaceStateStore another = Create(temp);

		WorkspaceStateWriteResult result = await another.UpdateAsync(
			FileName,
			typeInfo: s_typeInfo,
			update: current => FakeEntriesDocument.With(current, "e", 5),
			cancellationToken: Token
		);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, result.Outcome);
		Assert.AreSequenceEqual(["a", "b", "c", "d", "e"], KeysOf(await ReadDocumentAsync(recovering)));
		Assert.IsTrue(File.Exists(FilePathOf(another)));
		Assert.IsFalse(File.Exists(RecoveryPathOf(another)), "A publish of the file supersedes the recovery file.");
		Assert.IsEmpty(Directory.GetFiles(another.StateFolderPath, "*.tmp"));
	}

	[TestMethod]
	public async Task UpdateAsync_FromARecoveryFile_WhoseCallbackChangesNothing_LeavesTheRecoveryFileAsTheState()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = await UpdateThatLeavesOnlyARecoveryFileAsync(temp);

		WorkspaceStateWriteResult result = await store.UpdateAsync(FileName, typeInfo: s_typeInfo, update: _ => null, cancellationToken: Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Unchanged, result.Outcome);
		Assert.IsTrue(File.Exists(RecoveryPathOf(store)));
		Assert.IsFalse(File.Exists(FilePathOf(store)));
	}

	[TestMethod]
	public async Task WriteAsync_OverAMissingFileWithARecoveryFile_PublishesTheFileAndRemovesTheRecoveryFile()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = await UpdateThatLeavesOnlyARecoveryFileAsync(temp);

		WorkspaceStateWriteResult result = await store.WriteAsync(
			FileName,
			document: DocumentOf("whole"),
			typeInfo: s_typeInfo,
			cancellationToken: Token
		);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, result.Outcome);
		Assert.IsFalse(File.Exists(RecoveryPathOf(store)));
		Assert.AreSequenceEqual(["whole"], KeysOf(await ReadDocumentAsync(store)));
	}

	[TestMethod]
	public async Task ReadAsync_WhenTheFileExists_IgnoresAStaleRecoveryFile()
	{
		using var temp = new TemporaryDirectory();

		WorkspaceStateStore store = Create(temp);

		await store.WriteAsync(FileName, document: DocumentOf("current"), typeInfo: s_typeInfo, cancellationToken: Token);
		await File.WriteAllBytesAsync(RecoveryPathOf(store), JsonSerializer.SerializeToUtf8Bytes(DocumentOf("stale"), s_typeInfo), Token);

		Assert.AreSequenceEqual(["current"], KeysOf(await ReadDocumentAsync(store)));
	}

	[TestMethod]
	public async Task ReadAsync_OfADamagedRecoveryFile_FailsInsteadOfReportingTheFileMissing_AndUpdateAsyncLeavesItAlone()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);
		Directory.CreateDirectory(store.StateFolderPath);
		await File.WriteAllTextAsync(RecoveryPathOf(store), "{ this is not json", Token);
		bool called = false;

		WorkspaceStateReadResult<FakeEntriesDocument> read = await store.ReadAsync(FileName, s_typeInfo, Token);

		WorkspaceStateWriteResult updated = await store.UpdateAsync(
			FileName,
			typeInfo: s_typeInfo,

			update: current =>
			{
				called = true;
				return FakeEntriesDocument.With(current, "x", 1);
			},

			cancellationToken: Token
		);

		Assert.AreEqual(WorkspaceStateReadOutcome.Failed, read.Outcome);
		Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, updated.Outcome);
		Assert.IsFalse(called);
		Assert.IsFalse(File.Exists(FilePathOf(store)));
		Assert.AreEqual("{ this is not json", await File.ReadAllTextAsync(RecoveryPathOf(store), Token));
	}

	[TestMethod]
	public async Task ReadAsync_WhenTheRecoveryPathIsADirectory_FailsInsteadOfReportingTheFileMissing()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);
		Directory.CreateDirectory(RecoveryPathOf(store));

		WorkspaceStateReadResult<FakeEntriesDocument> read = await store.ReadAsync(FileName, s_typeInfo, Token);

		Assert.AreEqual(WorkspaceStateReadOutcome.Failed, read.Outcome);
		Assert.IsFalse(File.Exists(FilePathOf(store)));
	}

	[TestMethod]
	public async Task UpdateAsync_WhenTheMoveOntoTheFileWorksOnALaterAttempt_PublishesTheFileAndKeepsNoRecoveryFile()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore plain = Create(temp);
		await plain.WriteAsync(FileName, document: DocumentOf("a", "b", "c"), typeInfo: s_typeInfo, cancellationToken: Token);

		int movesOntoTheFile = 0;
		string filePath = FilePathOf(plain);

		var primitives = new AtomicFilePrimitives
		{
			ReplaceFile = (_, destination, _) =>
			{
				File.Delete(destination);
				throw new IOException("The replacement could not be moved.", UnableToMoveReplacement);
			},

			// The move of the writer fails, and so does the first attempt of the store; the second attempt of the store works.
			MoveFile = (staged, destination) =>
			{
				if (destination == filePath && ++movesOntoTheFile <= 2)
					throw new IOException("The file is held.", GenericIOFailure);

				AtomicFilePrimitives.Default.MoveFile(staged, destination);
			},
		};

		WorkspaceStateWriteResult result = await CreateWith(plain, primitives)
			.UpdateAsync(FileName, typeInfo: s_typeInfo, update: current => FakeEntriesDocument.With(current, "d", 4), cancellationToken: Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(3, movesOntoTheFile);
		Assert.IsFalse(File.Exists(RecoveryPathOf(plain)));
		Assert.IsEmpty(Directory.GetFiles(plain.StateFolderPath, "*.tmp"));
		Assert.AreSequenceEqual(["a", "b", "c", "d"], KeysOf(await ReadDocumentAsync(plain)));
	}

	[TestMethod]
	public async Task UpdateAsync_WhenAnotherWriterOccupiesTheFileDuringTheRecovery_UpdatesWhatThatWriterWrote()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore plain = Create(temp);
		await plain.WriteAsync(FileName, document: DocumentOf("a", "b", "c"), typeInfo: s_typeInfo, cancellationToken: Token);

		int movesOntoTheFile = 0;
		bool removed = false;
		int calls = 0;
		string filePath = FilePathOf(plain);

		var primitives = new AtomicFilePrimitives
		{
			ReplaceFile = (staged, destination, backup) =>
			{
				if (removed)
				{
					AtomicFilePrimitives.Default.ReplaceFile(staged, destination, backup);
					return;
				}

				removed = true;
				File.Delete(destination);

				throw new IOException("The replacement could not be moved.", UnableToMoveReplacement);
			},

			// The move of the writer fails. The other process then creates the file while the first attempt of the store fails, so the second
			// attempt finds the path occupied.
			MoveFile = (staged, destination) =>
			{
				if (destination != filePath)
				{
					AtomicFilePrimitives.Default.MoveFile(staged, destination);
					return;
				}

				if (++movesOntoTheFile == 2)
					File.WriteAllBytes(destination, JsonSerializer.SerializeToUtf8Bytes(DocumentOf("other"), s_typeInfo));

				throw new IOException("The file is held.", GenericIOFailure);
			},
		};

		WorkspaceStateWriteResult result = await CreateWith(plain, primitives)
			.UpdateAsync(
				FileName,
				typeInfo: s_typeInfo,

				update: current =>
				{
					calls++;
					return FakeEntriesDocument.With(current, "mine", 9);
				},

				cancellationToken: Token
			);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(2, calls, "The update must read what the other writer put there and run its callback again.");
		Assert.AreSequenceEqual(["mine", "other"], KeysOf(await ReadDocumentAsync(plain)));
		Assert.IsFalse(File.Exists(RecoveryPathOf(plain)));
		Assert.IsEmpty(Directory.GetFiles(plain.StateFolderPath, "*.tmp"));
	}

	[TestMethod]
	public async Task UpdateAsync_WhenNeitherTheFileNorTheRecoveryNameTakesTheContent_ReportsUnknownAndNamesTheStagedFile()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore plain = Create(temp);
		await plain.WriteAsync(FileName, document: DocumentOf("a", "b", "c"), typeInfo: s_typeInfo, cancellationToken: Token);

		var primitives = new AtomicFilePrimitives
		{
			ReplaceFile = (_, destination, _) =>
			{
				File.Delete(destination);
				throw new IOException("The replacement could not be moved.", UnableToMoveReplacement);
			},

			MoveFile = (_, _) => throw new IOException("Nothing can be moved.", GenericIOFailure),
		};

		WorkspaceStateWriteResult result = await CreateWith(plain, primitives)
			.UpdateAsync(FileName, typeInfo: s_typeInfo, update: current => FakeEntriesDocument.With(current, "d", 4), cancellationToken: Token);

		string[] staged = Directory.GetFiles(plain.StateFolderPath, "*.tmp");

		Assert.AreEqual(WorkspaceStateWriteOutcome.PublishStateUnknown, result.Outcome);
		Assert.HasCount(1, staged, "The staged file holds the only copy of the new content and stays.");
		Assert.IsNotNull(result.Exception);
		Assert.Contains(staged[0], result.Exception.Message);
		Assert.IsFalse(File.Exists(FilePathOf(plain)));
		Assert.IsFalse(File.Exists(RecoveryPathOf(plain)));
	}

	[TestMethod]
	public async Task UpdateAsync_WhenAStaleRecoveryFileExists_ReplacesItWithTheNewerContent()
	{
		using var temp = new TemporaryDirectory();

		WorkspaceStateStore plain = Create(temp);

		await plain.WriteAsync(FileName, document: DocumentOf("a"), typeInfo: s_typeInfo, cancellationToken: Token);
		await File.WriteAllBytesAsync(RecoveryPathOf(plain), JsonSerializer.SerializeToUtf8Bytes(DocumentOf("stale"), s_typeInfo), Token);

		WorkspaceStateWriteResult result = await CreateWith(plain, ReplaceThatRemovesTheFile(FilePathOf(plain)))
			.UpdateAsync(FileName, typeInfo: s_typeInfo, update: current => FakeEntriesDocument.With(current, "b", 2), cancellationToken: Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.PublishStateUnknown, result.Outcome);
		Assert.AreSequenceEqual(["a", "b"], KeysOf(await ReadDocumentAsync(plain)));
		Assert.IsEmpty(Directory.GetFiles(plain.StateFolderPath, "*.tmp"));
	}

	[TestMethod]
	[DataRow("entries.json.recovered")]
	[DataRow("ENTRIES.JSON.RECOVERED")]
	[DataRow(".recovered")]
	public async Task EveryMember_WithARecoveryFileName_Throws(string fileName)
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);

		await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.ReadAsync(fileName, Token));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.ReadAsync(fileName, s_typeInfo, Token));
		await Assert.ThrowsExactlyAsync<ArgumentException>(() => store.WriteAsync(fileName, new byte[] { 1 }, Token));

		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			store.WriteAsync(fileName, document: new FakeEntriesDocument(), typeInfo: s_typeInfo, cancellationToken: Token)
		);

		await Assert.ThrowsExactlyAsync<ArgumentException>(() =>
			store.UpdateAsync(fileName, typeInfo: s_typeInfo, update: current => current, cancellationToken: Token)
		);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task ReadAsync_WhileAnotherProcessHoldsTheFileWithoutSharing_WaitsAndReadsTheFile()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);
		await store.WriteAsync(FileName, document: DocumentOf("held"), typeInfo: s_typeInfo, cancellationToken: Token);

		FileStream holder = new(path: FilePathOf(store), mode: FileMode.Open, access: FileAccess.Read, share: FileShare.None);

		var release = Task.Run(
			async () =>
			{
				await Task.Delay(20, Token);
				await holder.DisposeAsync();
			},

			Token
		);

		WorkspaceStateReadResult<FakeEntriesDocument> read = await store.ReadAsync(FileName, s_typeInfo, Token);
		await release;

		Assert.AreEqual(WorkspaceStateReadOutcome.Read, read.Outcome, read.Exception?.Message);
		Assert.AreSequenceEqual(["held"], KeysOf(read.Value ?? new FakeEntriesDocument()));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public async Task ReadAsync_OfAFileThatStaysHeld_FailsAfterABoundWithTheSharingViolation()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);
		await store.WriteAsync(FileName, document: DocumentOf("held"), typeInfo: s_typeInfo, cancellationToken: Token);

		await using FileStream holder = new(path: FilePathOf(store), mode: FileMode.Open, access: FileAccess.Read, share: FileShare.None);

		WorkspaceStateReadResult<FakeEntriesDocument> read = await store.ReadAsync(FileName, s_typeInfo, Token);

		Assert.AreEqual(WorkspaceStateReadOutcome.Failed, read.Outcome);
		Assert.AreEqual(SharingViolation, read.Exception?.HResult);
	}
}
