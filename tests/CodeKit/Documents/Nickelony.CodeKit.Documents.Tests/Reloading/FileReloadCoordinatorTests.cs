using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Reloading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

[TestClass]
public sealed partial class FileReloadCoordinatorTests
{
	private static readonly string s_scripts = Path.GetFullPath(
		Path.Combine(path1: Path.GetTempPath(), path2: "file-reload-coordinator-tests", path3: "documents", path4: "scripts")
	);

	private static string Script(string name) => Path.Combine(s_scripts, name);

	private const string ReloadPromptResult = "reload";
	private const string KeepPromptResult = "keep";

	[TestMethod]
	public async Task QueueFiles_IgnoresBlankAndDuplicatePaths()
	{
		var reloadedPaths = new List<string>();

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			CreateHooks(filePath =>
			{
				reloadedPaths.Add(filePath);
				return CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded);
			})
		);

		coordinator.QueueFiles([string.Empty, "  ", Script("script.txt"), Script("script.txt")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		// The duplicate queue attempt must not produce a second reload; counting invocations is what
		// makes this test fail if de-duplication regresses.
		Assert.AreSequenceEqual([Script("script.txt")], [.. reloadedPaths]);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_NeverReloadsAnUntitledDocument_EvenForAFileNamedLikeIt()
	{
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot untitled = store.CreateUntitled("typed").Snapshot!;
		var reloadedPaths = new List<string>();

		var coordinator = new FileReloadCoordinator<string>(
			store,

			CreateHooks(filePath =>
			{
				reloadedPaths.Add(filePath);
				return CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded);
			})
		);

		// A path names a file, and an untitled document has none, so a change of a file of the same name is no change of the document.
		coordinator.QueueFiles([Script("Untitled-1"), Script("untitled-1")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.IsEmpty(reloadedPaths);
		Assert.IsTrue(store.TryGetSnapshot(untitled.DocumentUri, out DocumentSnapshot? tracked));
		Assert.AreEqual(untitled.Version, tracked.Version);
	}

	[TestMethod]
	[DataRow(true, 1)]
	[DataRow(false, 2)]
	public async Task QueueFiles_DuplicateComparison_FollowsTheStorePolicy(bool ignoreCase, int expectedReloads)
	{
		int reloads = 0;

		var documents = new TrackingReader(
			new DocumentStoreOptions { IdentityPolicy = new DocumentIdentityPolicy { DefaultPathComparison = new LocalPathComparisonPolicy(ignoreCase) } }
		);

		var coordinator = new FileReloadCoordinator<string>(
			documents,

			CreateHooks(filePath =>
			{
				reloads++;
				return CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded);
			})
		);

		coordinator.QueueFiles([Script("script.txt"), Script("SCRIPT.TXT")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreEqual(expectedReloads, reloads);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_ReloadedAndUnchangedResults_AreSkipped()
	{
		var failures = new List<DocumentReloadResult>();

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			CreateHooks(
				filePath =>
					CreateReloadResult(
						filePath,

						filePath.EndsWith("reloaded.txt", StringComparison.Ordinal) ? DocumentReloadOutcome.Reloaded
							: filePath.EndsWith("unchanged.txt", StringComparison.Ordinal) ? DocumentReloadOutcome.Unchanged
							: DocumentReloadOutcome.ReadFailed
					),

				failures.Add
			)
		);

		coordinator.QueueFiles([Script("reloaded.txt"), Script("unchanged.txt"), Script("failed.txt")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.HasCount(1, failures);
		Assert.AreEqual(DocumentReloadOutcome.ReadFailed, failures[0].Outcome);
		Assert.AreEqual(Script("failed.txt"), failures[0].RequestedIdentity.DocumentUri.LocalPath);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_AnUntrackedPath_IsDroppedWithoutAReload()
	{
		var reloaded = new List<string>();
		var documents = new TrackingReader(DocumentStoreOptions.Default, untracked: Script("closed.txt"));

		var coordinator = new FileReloadCoordinator<string>(
			documents,

			CreateHooks(filePath =>
			{
				reloaded.Add(filePath);
				return CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded);
			})
		);

		coordinator.QueueFiles([Script("closed.txt"), Script("open.txt")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreSequenceEqual([Script("open.txt")], [.. reloaded]);
		Assert.AreEqual(0, coordinator.PendingFileCount);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_ResolvedConflict_SkipsFailureReporting()
	{
		string? promptedDocumentId = null;
		DocumentReloadOutcome? promptedOutcome = null;
		string? forwardedChoice = null;

		var failures = new List<DocumentReloadResult>();

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			new FileReloadHooks<string>
			{
				DecideConflictAsync = (result, _) =>
				{
					promptedDocumentId = result.RequestedIdentity.DocumentUri.LocalPath;
					promptedOutcome = result.Outcome;

					return Task.FromResult(KeepPromptResult);
				},

				ReloadDocumentAsync = (filePath, _) => Task.FromResult(CreateReloadResult(filePath, DocumentReloadOutcome.ExternalFileConflict)),

				ReportReloadFailureAsync = (result, _) =>
				{
					failures.Add(result);
					return Task.CompletedTask;
				},

				ResolveConflictAsync = (result, choice, _) =>
				{
					// The stub resolves with logical content regardless of the prompt result, but records
					// the forwarded choice so the prompt-to-resolver data flow is pinned.
					forwardedChoice = choice;

					return Task.FromResult<DocumentConflictResolutionResult?>(
						new DocumentConflictResolutionResult(
							Outcome: DocumentConflictResolutionOutcome.ResolvedWithLogical,
							Mode: DocumentConflictResolutionMode.ResolveWithLogical,
							RequestedIdentity: result.RequestedIdentity,
							Snapshot: result.Snapshot,
							ObservedOnDiskStamp: null,
							Failure: null
						)
					);
				},
			}
		);

		coordinator.QueueFiles([Script("conflict.txt")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreEqual(Script("conflict.txt"), promptedDocumentId);
		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, promptedOutcome);
		Assert.AreEqual(KeepPromptResult, forwardedChoice);
		Assert.IsEmpty(failures);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_ANullDecision_ReachesTheResolverUnread()
	{
		bool resolverCalled = false;
		string? forwardedDecision = "not called";

		var failures = new List<DocumentReloadResult>();

		FileReloadCoordinator<string?> coordinator = new(
			new TrackingReader(DocumentStoreOptions.Default),
			new FileReloadHooks<string?>
			{
				ReloadDocumentAsync = (filePath, _) => Task.FromResult(CreateReloadResult(filePath, DocumentReloadOutcome.ExternalFileConflict)),

				// The coordinator reads no decision: a null answer is handed to the resolver like any other.
				DecideConflictAsync = (_, _) => Task.FromResult<string?>(null),

				ResolveConflictAsync = (_, decision, _) =>
				{
					resolverCalled = true;
					forwardedDecision = decision;

					return Task.FromResult<DocumentConflictResolutionResult?>(null);
				},

				ReportReloadFailureAsync = (result, _) =>
				{
					failures.Add(result);
					return Task.CompletedTask;
				},
			}
		);

		coordinator.QueueFiles([Script("conflict.txt")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.IsTrue(resolverCalled);
		Assert.IsNull(forwardedDecision);
		Assert.HasCount(1, failures);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_UnresolvedConflict_IsReported()
	{
		var failures = new List<DocumentReloadResult>();

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			CreateHooks(filePath => CreateReloadResult(filePath, DocumentReloadOutcome.ExternalFileConflict), failures.Add, (result, _) => null)
		);

		coordinator.QueueFiles([Script("conflict.txt")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.HasCount(1, failures);
		Assert.AreEqual(Script("conflict.txt"), failures[0].RequestedIdentity.DocumentUri.LocalPath);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_ConflictWithoutResolver_IsReported()
	{
		var failures = new List<DocumentReloadResult>();
		int promptCount = 0;

		// A coordinator without a resolver reports the conflict through the failure callback without
		// prompting: an answer that no resolver would consume must not reach the host.
		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			new FileReloadHooks<string>
			{
				DecideConflictAsync = (_, _) =>
				{
					promptCount++;
					return Task.FromResult(ReloadPromptResult);
				},

				ReloadDocumentAsync = (filePath, _) => Task.FromResult(CreateReloadResult(filePath, DocumentReloadOutcome.ExternalFileConflict)),

				ReportReloadFailureAsync = (result, _) =>
				{
					failures.Add(result);
					return Task.CompletedTask;
				},
			}
		);

		coordinator.QueueFiles([Script("conflict.txt")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreEqual(0, promptCount);
		Assert.HasCount(1, failures);
		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, failures[0].Outcome);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_FileQueuedDuringThePass_IsReloadedByTheSamePass()
	{
		var reloaded = new List<string>();

		FileReloadCoordinator<string>? coordinator = null;
		int pendingCountSeenInsideThePass = -1;

		coordinator = CreateCoordinator(
			CreateHooks(filePath =>
			{
				if (filePath.EndsWith("one.txt", StringComparison.Ordinal))
				{
					coordinator!.QueueFiles([Script("two.txt")]);
					pendingCountSeenInsideThePass = coordinator.PendingFileCount;
				}

				reloaded.Add(filePath);
				return CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded);
			})
		);

		coordinator.QueueFiles([Script("one.txt")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		// The file being reloaded stays counted until it is done, beside the one queued during its reload.
		Assert.AreEqual(2, pendingCountSeenInsideThePass);
		Assert.AreSequenceEqual([Script("one.txt"), Script("two.txt")], [.. reloaded]);
		Assert.AreEqual(0, coordinator.PendingFileCount);
		Assert.IsFalse(coordinator.IsRunning);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_PathRequeuedDuringItsOwnReload_IsReloadedAgain()
	{
		var reloaded = new List<string>();
		FileReloadCoordinator<string>? coordinator = null;

		coordinator = CreateCoordinator(
			CreateHooks(filePath =>
			{
				// The file can change again while it is reloaded, for example when a resolution writes it; the re-queue must not be dropped as a
				// duplicate of the entry being reloaded.
				if (reloaded.Count == 0)
					coordinator!.QueueFiles([filePath]);

				reloaded.Add(filePath);
				return CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded);
			})
		);

		coordinator.QueueFiles([Script("one.txt")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreSequenceEqual([Script("one.txt"), Script("one.txt")], [.. reloaded]);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_ACallWhileAPassRuns_JoinsIt_AndThePassStartsOnTheCallerThread()
	{
		var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var reloaded = new List<string>();

		int callerThread = Environment.CurrentManagedThreadId;
		int hookThread = -1;
		int firstHookThread = -1;

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			new FileReloadHooks<string>
			{
				ReloadDocumentAsync = async (filePath, _) =>
				{
					hookThread = Environment.CurrentManagedThreadId;

					if (firstHookThread < 0)
						firstHookThread = hookThread;

					await release.Task;

					lock (reloaded)
						reloaded.Add(filePath);

					return CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded);
				},
			}
		);

		coordinator.QueueFiles([Script("one.txt")]);
		Task first = coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		coordinator.QueueFiles([Script("two.txt")]);
		Task joined = coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.IsTrue(coordinator.IsRunning);
		release.SetResult();
		await Task.WhenAll(first, joined);

		Assert.AreSequenceEqual([Script("one.txt"), Script("two.txt")], [.. reloaded]);

		// A host whose hooks need its UI thread starts the pass there; the hooks after the first await may run elsewhere.
		Assert.AreEqual(callerThread, firstHookThread);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_PathRequeuedDuringItsOwnThrowingReload_IsNotDuplicated()
	{
		var reloaded = new List<string>();

		bool fail = true;
		FileReloadCoordinator<string>? coordinator = null;

		coordinator = CreateCoordinator(
			CreateHooks(filePath =>
			{
				if (fail)
				{
					// The callback re-queues its own path and then fails: the failed pass keeps the path
					// queued, and the re-queue must not add a second entry for it.
					coordinator!.QueueFiles([filePath]);
					throw new InvalidOperationException("Host callback failure.");
				}

				reloaded.Add(filePath);
				return CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded);
			})
		);

		coordinator.QueueFiles([Script("one.txt")]);
		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken));

		fail = false;
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		// One entry per path: the re-queued copy was folded into the entry the failed pass retained.
		Assert.AreSequenceEqual([Script("one.txt")], [.. reloaded]);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_CallbackThrows_RetainsPendingEntriesAndEndsThePass()
	{
		var reloaded = new List<string>();
		bool fail = true;

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			CreateHooks(filePath =>
			{
				if (fail && filePath.EndsWith("throw.txt", StringComparison.Ordinal))
					throw new InvalidOperationException("Host callback failure.");

				reloaded.Add(filePath);
				return CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded);
			})
		);

		coordinator.QueueFiles([Script("one.txt"), Script("throw.txt"), Script("three.txt")]);
		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken));

		Assert.IsFalse(coordinator.IsRunning);
		Assert.AreSequenceEqual([Script("one.txt")], [.. reloaded]);

		// The entry whose callback threw and the entries behind it stay queued for the next pass.
		fail = false;
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreSequenceEqual([Script("one.txt"), Script("throw.txt"), Script("three.txt")], [.. reloaded]);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_FailedResolution_IsReportedAsOriginalConflict()
	{
		var failures = new List<DocumentReloadResult>();

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			CreateHooks(
				filePath => CreateReloadResult(filePath, DocumentReloadOutcome.ExternalFileConflict),
				failures.Add,

				(result, _) =>
					new DocumentConflictResolutionResult(
						Outcome: DocumentConflictResolutionOutcome.ExternalFileConflict,
						Mode: DocumentConflictResolutionMode.ResolveWithDisk,
						RequestedIdentity: result.RequestedIdentity,
						Snapshot: result.Snapshot,
						ObservedOnDiskStamp: null,
						Failure: null
					)
			)
		);

		coordinator.QueueFiles([Script("conflict.txt")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		// The coordinator reports the original conflict; the resolution outcome is not surfaced.
		Assert.HasCount(1, failures);
		Assert.AreEqual(DocumentReloadOutcome.ExternalFileConflict, failures[0].Outcome);
	}

	[TestMethod]
	public void QueueFiles_ANullPath_Throws()
	{
		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			CreateHooks(filePath => CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded))
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => coordinator.QueueFiles(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => coordinator.QueueFiles([null!]));
	}

	[TestMethod]
	public void Constructor_AResolverWithoutADecision_Throws()
	{
		// A missing decision delegate is an error only when a resolver would consume the decision.
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			CreateCoordinator(
				new FileReloadHooks<string>
				{
					ReloadDocumentAsync = (_, _) => Task.FromResult(CreateReloadResult("one.txt", DocumentReloadOutcome.Reloaded)),
					ResolveConflictAsync = (_, _, _) => Task.FromResult<DocumentConflictResolutionResult?>(null),
				}
			)
		);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_CanceledResult_StopsPassWithoutReportingFailure()
	{
		var reloaded = new List<string>();
		var reported = new List<DocumentReloadResult>();

		DocumentReloadOutcome outcome = DocumentReloadOutcome.Canceled;

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			CreateHooks(
				filePath =>
				{
					// The store reports Canceled for the first path - for example because it was disposed while
					// the reload ran; the pass stops without reporting a failure.
					reloaded.Add(filePath);
					return CreateReloadResult(filePath, outcome);
				},

				reportReloadFailure: reported.Add
			)
		);

		coordinator.QueueFiles([Script("one.txt"), Script("two.txt")]);
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreSequenceEqual([Script("one.txt")], [.. reloaded]);
		Assert.IsEmpty(reported);

		// The canceled entry and the entries after it stayed queued for a later pass.
		outcome = DocumentReloadOutcome.Reloaded;
		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreSequenceEqual([Script("one.txt"), Script("one.txt"), Script("two.txt")], [.. reloaded]);
	}

	[TestMethod]
	public async Task ProcessQueuedFilesAsync_CanceledMidPass_KeepsRemainingEntriesAndEndsThePass()
	{
		var reloaded = new List<string>();
		using var cancellation = new CancellationTokenSource();

		FileReloadCoordinator<string> coordinator = CreateCoordinator(
			CreateHooks(filePath =>
			{
				// The host cancels while the first path is processed; the pass stops before the second
				// path and must retain it for the next pass.
				reloaded.Add(filePath);
				cancellation.Cancel();

				return CreateReloadResult(filePath, DocumentReloadOutcome.Reloaded);
			})
		);

		coordinator.QueueFiles([Script("one.txt"), Script("two.txt")]);
		await Assert.ThrowsAsync<OperationCanceledException>(() => coordinator.ProcessQueuedFilesAsync(cancellation.Token));

		Assert.IsFalse(coordinator.IsRunning);
		Assert.AreSequenceEqual([Script("one.txt")], [.. reloaded]);

		await coordinator.ProcessQueuedFilesAsync(TestContext.CancellationToken);

		Assert.AreSequenceEqual([Script("one.txt"), Script("two.txt")], [.. reloaded]);
	}

	private static FileReloadCoordinator<string> CreateCoordinator(FileReloadHooks<string> hooks) =>
		new(new TrackingReader(DocumentStoreOptions.Default), hooks);

	private static FileReloadHooks<string> CreateHooks(
		Func<string, DocumentReloadResult> reloadDocument,
		Action<DocumentReloadResult>? reportReloadFailure = null,
		Func<DocumentReloadResult, string, DocumentConflictResolutionResult?>? resolveConflict = null
	)
	{
		return new FileReloadHooks<string>
		{
			DecideConflictAsync = (_, _) => Task.FromResult(ReloadPromptResult),
			ReloadDocumentAsync = (filePath, _) => Task.FromResult(reloadDocument(filePath)),

			ReportReloadFailureAsync = reportReloadFailure is null
				? null
				: (result, _) =>
				{
					reportReloadFailure(result);
					return Task.CompletedTask;
				},

			ResolveConflictAsync = resolveConflict is null ? null : (result, choice, _) => Task.FromResult(resolveConflict(result, choice)),
		};
	}

	private static DocumentReloadResult CreateReloadResult(string filePath, DocumentReloadOutcome outcome) =>
		new(outcome, new(new DocumentKey(Guid.NewGuid()), TestDocumentUris.Of(filePath), 0), null);

	public required TestContext TestContext { get; set; }

	// Tracks every path except the one named untracked, so the coordinator reloads what a test queues.
	private sealed class TrackingReader(DocumentStoreOptions options, string? untracked = null) : IDocumentReader
	{
		public DocumentStoreOptions Options => options;

		public IReadOnlyList<DocumentSnapshot> GetSnapshots() => [];

		public IReadOnlyList<DocumentSnapshot> GetSnapshotsUnderFolder(string? folderPath) => [];

		public bool TryGetSnapshot(DocumentUri? documentUri, [NotNullWhen(true)] out DocumentSnapshot? snapshot)
		{
			snapshot = documentUri is not null && documentUri.LocalPath != untracked ? TestSnapshots.Create(documentUri, string.Empty) : null;
			return snapshot is not null;
		}

		public bool TryGetSnapshot(DocumentKey documentKey, [NotNullWhen(true)] out DocumentSnapshot? snapshot) =>
			throw new NotSupportedException();
	}
}
