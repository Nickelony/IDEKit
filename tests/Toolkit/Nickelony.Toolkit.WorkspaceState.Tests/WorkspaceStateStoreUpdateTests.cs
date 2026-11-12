using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState.Tests;

/// <summary>
/// Covers the update of the document of a state file: that it keeps the entries other writers made, inside the process and against another process,
/// and that it never writes over a file it cannot read.
/// </summary>
[TestClass]
public sealed class WorkspaceStateStoreUpdateTests
{
	private const string FileName = "entries.json";

	private static readonly JsonTypeInfo<FakeEntriesDocument> s_typeInfo = TestEntriesSerialization.Default.FakeEntriesDocument;

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static WorkspaceStateStore Create(TemporaryDirectory temp) =>
		WorkspaceStateStore.CreateInWorkspace(temp.Path, ".state", LocalPathComparisonPolicy.ForCurrentPlatform);

	private async Task<FakeEntriesDocument> ReadDocumentAsync(WorkspaceStateStore store)
	{
		WorkspaceStateReadResult<FakeEntriesDocument> read = await store.ReadAsync(FileName, s_typeInfo, Token);

		Assert.AreEqual(WorkspaceStateReadOutcome.Read, read.Outcome);
		return read.Value ?? throw new InvalidOperationException("The read holds no document.");
	}

	// Another process does not take the lock of this one, so the test writes the file directly.
	private static void WriteAsAnotherProcess(WorkspaceStateStore store, FakeEntriesDocument document)
	{
		Directory.CreateDirectory(store.StateFolderPath);
		File.WriteAllBytes(Path.Combine(store.StateFolderPath, FileName), JsonSerializer.SerializeToUtf8Bytes(document, s_typeInfo));
	}

	[TestMethod]
	public async Task UpdateAsync_OfAMissingFile_PassesNullAndCreatesTheFile()
	{
		using var temp = new TemporaryDirectory();

		WorkspaceStateStore store = Create(temp);
		bool sawNull = false;

		WorkspaceStateWriteResult result = await store.UpdateAsync(
			FileName,
			typeInfo: s_typeInfo,

			update: current =>
			{
				sawNull = current is null;
				return FakeEntriesDocument.With(current, "a", 1);
			},

			cancellationToken: Token
		);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, result.Outcome);
		Assert.IsTrue(sawNull);
		Assert.AreEqual(1, (await ReadDocumentAsync(store)).Entries["a"]);
	}

	[TestMethod]
	public async Task UpdateAsync_ThatReturnsNull_ChangesNothingAndCreatesNothing()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);

		WorkspaceStateWriteResult result = await store.UpdateAsync(FileName, typeInfo: s_typeInfo, update: _ => null, cancellationToken: Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Unchanged, result.Outcome);
		Assert.IsFalse(Directory.Exists(store.StateFolderPath));
	}

	[TestMethod]
	public async Task UpdateAsync_ThatProducesTheContentOfTheFile_PublishesNothing()
	{
		using var temp = new TemporaryDirectory();

		WorkspaceStateStore plain = Create(temp);
		int publishes = 0;

		var counting = new AtomicFilePrimitives
		{
			ReplaceFile = (staged, destination, backup) =>
			{
				publishes++;
				AtomicFilePrimitives.Default.ReplaceFile(staged, destination, backup);
			},

			MoveFile = (staged, destination) =>
			{
				publishes++;
				AtomicFilePrimitives.Default.MoveFile(staged, destination);
			},
		};

		var store = new WorkspaceStateStore(
			normalizedRootFolderPath: plain.RootFolderPath,
			normalizedStateFolderPath: plain.StateFolderPath,
			pathComparison: plain.PathComparison,
			primitives: counting
		);

		Assert.AreEqual(
			WorkspaceStateWriteOutcome.Written,

			(
				await store.UpdateAsync(FileName, typeInfo: s_typeInfo, update: c => FakeEntriesDocument.With(c, "a", 1), cancellationToken: Token)
			).Outcome
		);

		Assert.AreEqual(1, publishes);

		Assert.AreEqual(
			WorkspaceStateWriteOutcome.Unchanged,

			(
				await store.UpdateAsync(FileName, typeInfo: s_typeInfo, update: c => FakeEntriesDocument.With(c, "a", 1), cancellationToken: Token)
			).Outcome
		);

		Assert.AreEqual(1, publishes);
	}

	[TestMethod]
	public async Task UpdateAsync_OfAFileThatDoesNotDecode_FailsWithoutCallingTheCallbackAndLeavesTheFile()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);
		Directory.CreateDirectory(store.StateFolderPath);
		string path = Path.Combine(store.StateFolderPath, FileName);
		const string written = "{ \"Entries\": { \"a\": 1 }, \"FromANewerVersion\": [";
		await File.WriteAllTextAsync(path, written, Token);
		bool called = false;

		WorkspaceStateWriteResult result = await store.UpdateAsync(
			FileName,
			typeInfo: s_typeInfo,

			update: current =>
			{
				called = true;
				return current;
			},

			cancellationToken: Token
		);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, result.Outcome);
		Assert.IsNotNull(result.Exception);
		Assert.IsFalse(called);
		Assert.AreEqual(written, await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task UpdateAsync_OfAFileOverTheSizeBound_FailsWithoutCallingTheCallbackAndLeavesTheFile()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);

		string path = Path.Combine(store.StateFolderPath, FileName);
		bool called = false;

		StateFileTestHelpers.CreateOversized(path);

		WorkspaceStateWriteResult result = await store.UpdateAsync(
			FileName,
			typeInfo: s_typeInfo,

			update: current =>
			{
				called = true;
				return current;
			},

			cancellationToken: Token
		);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<IOException>(result.Exception);
		Assert.IsFalse(called);
		Assert.AreEqual(StateFileTestHelpers.OversizedByteCount, new FileInfo(path).Length);
	}

	[TestMethod]
	public async Task UpdateAsync_OfAnUnreadableFile_FailsAndLeavesIt()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);
		Directory.CreateDirectory(Path.Combine(store.StateFolderPath, FileName));

		WorkspaceStateWriteResult result = await store.UpdateAsync(
			FileName,
			typeInfo: s_typeInfo,
			update: c => FakeEntriesDocument.With(c, "a", 1),
			cancellationToken: Token
		);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, result.Outcome);
		Assert.IsTrue(Directory.Exists(Path.Combine(store.StateFolderPath, FileName)));
	}

	[TestMethod]
	public async Task UpdateAsync_KeepsTheEntriesThatAnotherStoreOverTheSameFolderWrote()
	{
		using var temp = new TemporaryDirectory();

		WorkspaceStateStore first = Create(temp);
		WorkspaceStateStore second = Create(temp);

		await first.UpdateAsync(FileName, typeInfo: s_typeInfo, update: c => FakeEntriesDocument.With(c, "from-first", 1), cancellationToken: Token);

		await second.UpdateAsync(
			FileName,
			typeInfo: s_typeInfo,
			update: c => FakeEntriesDocument.With(c, "from-second", 2),
			cancellationToken: Token
		);

		await first.UpdateAsync(FileName, typeInfo: s_typeInfo, update: c => FakeEntriesDocument.With(c, "again-first", 3), cancellationToken: Token);

		FakeEntriesDocument document = await ReadDocumentAsync(first);

		Assert.AreSequenceEqual(["from-first", "from-second", "again-first"], [.. document.Entries.Keys], SequenceOrder.InAnyOrder);
	}

	[TestMethod]
	public async Task UpdateAsync_FromManyThreadsAndTwoStores_LosesNoEntry()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore[] stores = [Create(temp), Create(temp)];
		const int count = 32;

		var outcomes = new WorkspaceStateWriteOutcome[count];

		await Parallel.ForEachAsync(
			Enumerable.Range(0, count),
			new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = Token },

			async (index, token) =>
			{
				WorkspaceStateWriteResult result = await stores[index % 2]
					.UpdateAsync(
						FileName,
						typeInfo: s_typeInfo,
						update: c => FakeEntriesDocument.With(c, $"entry-{index}", index),
						cancellationToken: token
					);

				outcomes[index] = result.Outcome;
			}
		);

		FakeEntriesDocument document = await ReadDocumentAsync(stores[0]);

		Assert.IsTrue(outcomes.All(outcome => outcome is WorkspaceStateWriteOutcome.Written), string.Join(", ", outcomes));
		Assert.HasCount(count, document.Entries);

		for (int index = 0; index < count; index++)
			Assert.AreEqual(index, document.Entries[$"entry-{index}"]);
	}

	[TestMethod]
	public async Task UpdateAsync_AgainstAWriteByAnotherProcess_ReadsTheFileAgainAndKeepsItsEntry()
	{
		using var temp = new TemporaryDirectory();

		WorkspaceStateStore store = Create(temp);
		int calls = 0;

		WorkspaceStateWriteResult result = await store.UpdateAsync(
			FileName,
			typeInfo: s_typeInfo,

			update: current =>
			{
				// The other process publishes after this update read the file and before it publishes.
				if (++calls == 1)
					WriteAsAnotherProcess(store, FakeEntriesDocument.With(null, "from-the-other-process", 9));

				return FakeEntriesDocument.With(current, "mine", 1);
			},

			cancellationToken: Token
		);

		FakeEntriesDocument document = await ReadDocumentAsync(store);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(2, calls);

		Assert.AreSequenceEqual(["from-the-other-process", "mine"], [.. document.Entries.Keys], SequenceOrder.InAnyOrder);
	}

	[TestMethod]
	public async Task UpdateAsync_OfAMissingFile_WhenAnotherProcessCreatesItBeforeThePublish_KeepsItsEntry()
	{
		using var temp = new TemporaryDirectory();

		WorkspaceStateStore plain = Create(temp);
		int calls = 0;
		bool created = false;

		// The other process creates the file after this update read it as missing, so the move onto the free name finds it occupied.
		var racing = new AtomicFilePrimitives
		{
			MoveFile = (staged, destination) =>
			{
				if (!created)
				{
					created = true;
					WriteAsAnotherProcess(plain, FakeEntriesDocument.With(null, "from-the-other-process", 9));
				}

				AtomicFilePrimitives.Default.MoveFile(staged, destination);
			},
		};

		var store = new WorkspaceStateStore(
			normalizedRootFolderPath: plain.RootFolderPath,
			normalizedStateFolderPath: plain.StateFolderPath,
			pathComparison: plain.PathComparison,
			primitives: racing
		);

		WorkspaceStateWriteResult result = await store.UpdateAsync(
			FileName,
			typeInfo: s_typeInfo,

			update: current =>
			{
				calls++;
				return FakeEntriesDocument.With(current, "mine", 1);
			},

			cancellationToken: Token
		);

		FakeEntriesDocument document = await ReadDocumentAsync(plain);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(2, calls, "The update must read the file the other process created and run its callback again.");

		Assert.AreSequenceEqual(["from-the-other-process", "mine"], [.. document.Entries.Keys], SequenceOrder.InAnyOrder);

		Assert.IsEmpty(Directory.GetFiles(plain.StateFolderPath, "*.tmp"));
	}

	[TestMethod]
	public async Task UpdateAsync_WhenAnotherProcessDeletesTheFileBeforeTheReplace_DoesNotBringItsEntriesBack()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore plain = Create(temp);
		await plain.WriteAsync(FileName, document: FakeEntriesDocument.With(null, "forgotten", 1), typeInfo: s_typeInfo, cancellationToken: Token);

		int calls = 0;
		bool deleted = false;

		// The other process deletes the file to forget the state, after this update read it and before the replace.
		var racing = new AtomicFilePrimitives
		{
			ReplaceFile = (staged, destination, backup) =>
			{
				if (!deleted)
				{
					deleted = true;
					File.Delete(destination);

					throw new FileNotFoundException("The file was deleted.", destination);
				}

				AtomicFilePrimitives.Default.ReplaceFile(staged, destination, backup);
			},
		};

		var store = new WorkspaceStateStore(
			normalizedRootFolderPath: plain.RootFolderPath,
			normalizedStateFolderPath: plain.StateFolderPath,
			pathComparison: plain.PathComparison,
			primitives: racing
		);

		WorkspaceStateWriteResult result = await store.UpdateAsync(
			FileName,
			typeInfo: s_typeInfo,

			update: current =>
			{
				calls++;
				return FakeEntriesDocument.With(current, "mine", 1);
			},

			cancellationToken: Token
		);

		FakeEntriesDocument document = await ReadDocumentAsync(plain);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, result.Outcome);
		Assert.AreEqual(2, calls, "The update must read the file as missing and run its callback again.");
		Assert.AreSequenceEqual(["mine"], [.. document.Entries.Keys]);
	}

	[TestMethod]
	public async Task UpdateAsync_AgainstAFileThatKeepsChanging_FailsAfterABoundAndLeavesTheOtherWriteIntact()
	{
		using var temp = new TemporaryDirectory();

		WorkspaceStateStore store = Create(temp);
		int calls = 0;

		WorkspaceStateWriteResult result = await store.UpdateAsync(
			FileName,
			typeInfo: s_typeInfo,

			update: current =>
			{
				int call = ++calls;
				WriteAsAnotherProcess(store, FakeEntriesDocument.With(null, "other", call));

				return FakeEntriesDocument.With(current, "mine", 1);
			},

			cancellationToken: Token
		);

		FakeEntriesDocument document = await ReadDocumentAsync(store);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<IOException>(result.Exception);
		Assert.IsGreaterThan(1, calls);
		Assert.AreSequenceEqual(["other"], [.. document.Entries.Keys]);
		Assert.AreEqual(calls, document.Entries["other"]);
	}

	[TestMethod]
	public async Task UpdateAsync_WhereTheCallbackThrows_PropagatesAndLeavesTheFileAndTheLockFree()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);
		await store.UpdateAsync(FileName, typeInfo: s_typeInfo, update: c => FakeEntriesDocument.With(c, "kept", 1), cancellationToken: Token);

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			store.UpdateAsync(
				FileName,
				typeInfo: s_typeInfo,
				update: _ => throw new InvalidOperationException("the callback failed"),
				cancellationToken: Token
			)
		);

		WorkspaceStateWriteResult result = await store
			.UpdateAsync(FileName, typeInfo: s_typeInfo, update: c => FakeEntriesDocument.With(c, "after", 2), cancellationToken: Token)
			.WaitAsync(TimeSpan.FromSeconds(30), Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, result.Outcome);

		Assert.AreSequenceEqual(["kept", "after"], [.. (await ReadDocumentAsync(store)).Entries.Keys], SequenceOrder.InAnyOrder);
	}

	[TestMethod]
	public async Task UpdateAsync_WhileTheLockIsHeld_IsCanceledWhenItsTokenIsCanceled()
	{
		using var temp = new TemporaryDirectory();

		WorkspaceStateStore store = Create(temp);

		using var entered = new ManualResetEventSlim();
		using var release = new ManualResetEventSlim();

		Task<WorkspaceStateWriteResult> holder = Task.Run(
			() =>
				store.UpdateAsync(
					FileName,
					typeInfo: s_typeInfo,

					update: current =>
					{
						entered.Set();
						release.Wait(Token);

						return FakeEntriesDocument.With(current, "holder", 1);
					},

					cancellationToken: Token
				),

			Token
		);

		Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(30), Token));

		using var waiterToken = new CancellationTokenSource();
		bool waiterCalled = false;

		Task<WorkspaceStateWriteResult> waiter = store.UpdateAsync(
			FileName,
			typeInfo: s_typeInfo,

			update: current =>
			{
				waiterCalled = true;
				return current;
			},

			cancellationToken: waiterToken.Token
		);

		await waiterToken.CancelAsync();

		Assert.AreEqual(WorkspaceStateWriteOutcome.Canceled, (await waiter).Outcome);
		Assert.IsFalse(waiterCalled);

		release.Set();

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, (await holder).Outcome);
		Assert.AreEqual(1, (await ReadDocumentAsync(store)).Entries["holder"]);
	}

	[TestMethod]
	public async Task UpdateAsync_WithACanceledToken_IsCanceledAndDoesNotCallTheCallback()
	{
		using var temp = new TemporaryDirectory();
		WorkspaceStateStore store = Create(temp);
		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();
		bool called = false;

		WorkspaceStateWriteResult result = await store.UpdateAsync(
			FileName,
			typeInfo: s_typeInfo,

			update: current =>
			{
				called = true;
				return current;
			},

			cancellationToken: canceled.Token
		);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Canceled, result.Outcome);
		Assert.IsFalse(called);
		Assert.IsFalse(Directory.Exists(store.StateFolderPath));
	}

	[TestMethod]
	public async Task WriteAsync_WaitsForTheUpdateOfTheSameFile()
	{
		using var temp = new TemporaryDirectory();

		WorkspaceStateStore store = Create(temp);

		using var entered = new ManualResetEventSlim();
		using var release = new ManualResetEventSlim();

		Task<WorkspaceStateWriteResult> update = Task.Run(
			() =>
				store.UpdateAsync(
					FileName,
					typeInfo: s_typeInfo,

					update: current =>
					{
						entered.Set();
						release.Wait(Token);

						return FakeEntriesDocument.With(current, "update", 1);
					},

					cancellationToken: Token
				),

			Token
		);

		Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(30), Token));

		Task<WorkspaceStateWriteResult> write = store.WriteAsync(
			FileName,
			document: FakeEntriesDocument.With(null, "write", 2),
			typeInfo: s_typeInfo,
			cancellationToken: Token
		);

		await Task.Delay(100, Token);

		Assert.IsFalse(write.IsCompleted);

		release.Set();
		await Task.WhenAll(update, write);

		Assert.AreSequenceEqual(["write"], [.. (await ReadDocumentAsync(store)).Entries.Keys]);
	}
}
