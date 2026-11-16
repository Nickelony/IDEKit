using System.Reflection;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// Covers the state and validation that the coordinator results share, and the typed members of each result.
/// </summary>
[TestClass]
public sealed class DocumentViewCoordinatorResultTests
{
	private static readonly DocumentViewSynchronizationResult s_unsynchronized = DocumentViewSynchronizationResult.Unsynchronized([
		DocumentViewSynchronizationIssue.FailedView("view"),
	]);

	private static readonly DocumentViewSynchronizationResult s_blocked = DocumentViewSynchronizationResult.Blocked([
		DocumentViewSynchronizationIssue.FailedView("view"),
	]);

	private static readonly DocumentSnapshot s_snapshot = TestSnapshots.Create("doc.lua", "content");
	private static readonly DocumentSnapshot s_blockedSnapshot = TestSnapshots.Create("blocked.lua", "content");

	private static readonly DocumentRequestIdentity s_identity = new(s_snapshot.DocumentKey, s_snapshot.DocumentUri, s_snapshot.Version);
	private static readonly DocumentOperationFailure s_failure = new("code", "message");

	private static DocumentMutationResult MutationStore =>
		new(Outcome: DocumentMutationOutcome.Changed, RequestedIdentity: s_identity, Snapshot: s_snapshot);

	private static DocumentRenameResult RenameStore =>
		new(Outcome: DocumentRenameOutcome.Renamed, RequestedIdentity: s_identity, Snapshot: s_snapshot, Failure: s_failure);

	private static DocumentSaveAsResult SaveAsStore =>
		new(Outcome: DocumentSaveAsOutcome.SavedAs, RequestedIdentity: s_identity, Snapshot: s_snapshot, Failure: s_failure);

	private static DocumentDeleteResult DeleteStore =>
		new(Outcome: DocumentDeleteOutcome.Deleted, RequestedIdentity: s_identity, Snapshot: s_snapshot, Failure: s_failure);

	private static DocumentCommitResult CommitStore =>
		new(Outcome: DocumentCommitOutcome.Committed, RequestedIdentity: s_identity, Snapshot: s_snapshot, Failure: s_failure);

	private static DocumentReloadResult ReloadStore =>
		new(Outcome: DocumentReloadOutcome.Reloaded, RequestedIdentity: s_identity, Snapshot: s_snapshot, Failure: s_failure);

	private static DocumentConflictResolutionResult ConflictResolutionStore =>
		new(
			Outcome: DocumentConflictResolutionOutcome.ResolvedWithDisk,
			Mode: DocumentConflictResolutionMode.ResolveWithDisk,
			RequestedIdentity: s_identity,
			Snapshot: s_snapshot,
			Failure: s_failure
		);

	private static DocumentDirectoryRenameResult DirectoryRenameStore =>
		new(
			Outcome: DocumentDirectoryRenameOutcome.Renamed,
			SourceDirectoryPath: "src",
			DestinationDirectoryPath: "dest",
			Snapshots: [s_snapshot],
			Failure: s_failure
		);

	private static DocumentDirectoryDeleteResult DirectoryDeleteStore =>
		new(Outcome: DocumentDirectoryDeleteOutcome.Deleted, DirectoryPath: "src", Snapshots: [s_snapshot], Failure: s_failure);

	private static void AssertReachedStoreContract<TStore, TResult>(TStore store, Func<TStore, DocumentViewSynchronizationResult, TResult> fromStore)
		where TStore : class
		where TResult : DocumentViewCoordinatorResult<TStore>
	{
		TResult synchronized = fromStore(store, DocumentViewSynchronizationResult.Synchronized);
		TResult unsynchronized = fromStore(store, s_unsynchronized);

		Assert.AreSame(store, synchronized.StoreResult);
		Assert.AreSame(DocumentViewSynchronizationResult.Synchronized, synchronized.ViewSynchronization);
		Assert.AreSame(store, unsynchronized.StoreResult);
		Assert.AreSame(s_unsynchronized, unsynchronized.ViewSynchronization);

		Assert.ThrowsExactly<ArgumentNullException>(() => fromStore(null!, DocumentViewSynchronizationResult.Synchronized));
		Assert.ThrowsExactly<ArgumentNullException>(() => fromStore(store, null!));

		ArgumentException blocked = Assert.ThrowsExactly<ArgumentException>(() => fromStore(store, s_blocked));

		Assert.AreEqual("viewSynchronization", blocked.ParamName);
	}

	private static void AssertBlockedContract<TStore, TBlocked>(
		TBlocked blockedPayload,
		Func<TBlocked, DocumentViewSynchronizationResult, DocumentViewCoordinatorResult<TStore>> blocked
	)
		where TStore : class
	{
		DocumentViewCoordinatorResult<TStore> result = blocked(blockedPayload, s_blocked);

		Assert.IsNull(result.StoreResult);
		Assert.AreSame(s_blocked, result.ViewSynchronization);

		Assert.ThrowsExactly<ArgumentNullException>(() => blocked(blockedPayload, null!));

		ArgumentException notBlocked = Assert.ThrowsExactly<ArgumentException>(() => blocked(blockedPayload, s_unsynchronized));

		Assert.AreEqual("viewSynchronization", notBlocked.ParamName);

		Assert.ThrowsExactly<ArgumentException>(() => blocked(blockedPayload, DocumentViewSynchronizationResult.Synchronized));
	}

	[TestMethod]
	public void FromStore_KeepsTheStoreResultAndTheSynchronizationAndRejectsBlockedViewsForEveryResult()
	{
		AssertReachedStoreContract(MutationStore, DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>.FromStore);
		AssertReachedStoreContract(RenameStore, DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>.FromStore);
		AssertReachedStoreContract(SaveAsStore, DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult>.FromStore);
		AssertReachedStoreContract(DeleteStore, DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>.FromStore);
		AssertReachedStoreContract(CommitStore, DocumentViewCoordinatorDocumentResult<DocumentCommitResult>.FromStore);
		AssertReachedStoreContract(ReloadStore, DocumentViewCoordinatorDocumentResult<DocumentReloadResult>.FromStore);

		AssertReachedStoreContract(ConflictResolutionStore, DocumentViewCoordinatorDocumentResult<DocumentConflictResolutionResult>.FromStore);

		AssertReachedStoreContract(DirectoryRenameStore, DocumentViewCoordinatorDirectoryResult<DocumentDirectoryRenameResult>.FromStore);
		AssertReachedStoreContract(DirectoryDeleteStore, DocumentViewCoordinatorDirectoryResult<DocumentDirectoryDeleteResult>.FromStore);
	}

	[TestMethod]
	public void Blocked_HasNoStoreResultAndRequiresBlockedViewsForEveryBlockableResult()
	{
		AssertBlockedContract<DocumentDeleteResult, DocumentSnapshot?>(
			s_blockedSnapshot,
			DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>.Blocked
		);

		AssertBlockedContract<DocumentCommitResult, DocumentSnapshot?>(
			s_blockedSnapshot,
			DocumentViewCoordinatorDocumentResult<DocumentCommitResult>.Blocked
		);

		AssertBlockedContract<DocumentReloadResult, DocumentSnapshot?>(
			s_blockedSnapshot,
			DocumentViewCoordinatorDocumentResult<DocumentReloadResult>.Blocked
		);

		AssertBlockedContract<DocumentConflictResolutionResult, DocumentSnapshot?>(
			s_blockedSnapshot,
			DocumentViewCoordinatorDocumentResult<DocumentConflictResolutionResult>.Blocked
		);

		AssertBlockedContract<DocumentDirectoryRenameResult, IReadOnlyList<DocumentSnapshot>>(
			[s_blockedSnapshot],
			DocumentViewCoordinatorDirectoryResult<DocumentDirectoryRenameResult>.Blocked
		);

		AssertBlockedContract<DocumentDirectoryDeleteResult, IReadOnlyList<DocumentSnapshot>>(
			[s_blockedSnapshot],
			DocumentViewCoordinatorDirectoryResult<DocumentDirectoryDeleteResult>.Blocked
		);
	}

	[TestMethod]
	public void Blocked_WithoutSourceSnapshots_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DocumentViewCoordinatorDirectoryResult<DocumentDirectoryRenameResult>.Blocked(null!, s_blocked)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DocumentViewCoordinatorDirectoryResult<DocumentDirectoryDeleteResult>.Blocked(null!, s_blocked)
		);
	}

	[TestMethod]
	public void ANeverBlockedResult_ForwardsTheMembersOfItsStoreResult()
	{
		var mutation = DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>.FromStore(MutationStore, s_unsynchronized);
		var rename = DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>.FromStore(RenameStore, s_unsynchronized);
		var saveAs = DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult>.FromStore(SaveAsStore, s_unsynchronized);

		Assert.AreSame(s_snapshot, mutation.StoreResult.Snapshot);
		Assert.AreEqual(DocumentMutationOutcome.Changed, mutation.StoreResult.Outcome);
		Assert.AreSame(s_snapshot, rename.StoreResult.Snapshot);
		Assert.AreEqual(DocumentRenameOutcome.Renamed, rename.StoreResult.Outcome);
		Assert.AreSame(s_failure, rename.StoreResult.Failure);
		Assert.AreSame(s_snapshot, saveAs.StoreResult.Snapshot);
		Assert.AreEqual(DocumentSaveAsOutcome.SavedAs, saveAs.StoreResult.Outcome);
		Assert.AreSame(s_failure, saveAs.StoreResult.Failure);
	}

	[TestMethod]
	public void StoreResult_IsDeclaredNonNullForTheResultsThatNeverBlockAndNullableForTheOthers()
	{
		var context = new NullabilityInfoContext();

		Type[] neverBlocked =
		[
			typeof(DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>),
			typeof(DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>),
			typeof(DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult>),
		];

		Type[] blockable =
		[
			typeof(DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>),
			typeof(DocumentViewCoordinatorDocumentResult<DocumentCommitResult>),
			typeof(DocumentViewCoordinatorDocumentResult<DocumentReloadResult>),
			typeof(DocumentViewCoordinatorDocumentResult<DocumentConflictResolutionResult>),
			typeof(DocumentViewCoordinatorDirectoryResult<DocumentDirectoryRenameResult>),
			typeof(DocumentViewCoordinatorDirectoryResult<DocumentDirectoryDeleteResult>),
		];

		foreach (Type type in neverBlocked)
		{
			Assert.AreEqual(
				NullabilityState.NotNull,
				context.Create(type.GetProperty(nameof(DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>.StoreResult))!).ReadState,
				type.Name
			);
		}

		foreach (Type type in blockable)
		{
			Assert.AreEqual(
				NullabilityState.Nullable,
				context.Create(type.GetProperty(nameof(DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>.StoreResult))!).ReadState,
				type.Name
			);
		}
	}

	[TestMethod]
	public void ABlockableResult_ForwardsTheMembersOfItsStoreResultWhenTheStoreWasReached()
	{
		var delete = DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>.FromStore(DeleteStore, s_unsynchronized);
		var commit = DocumentViewCoordinatorDocumentResult<DocumentCommitResult>.FromStore(CommitStore, s_unsynchronized);
		var reload = DocumentViewCoordinatorDocumentResult<DocumentReloadResult>.FromStore(ReloadStore, s_unsynchronized);

		var conflict = DocumentViewCoordinatorDocumentResult<DocumentConflictResolutionResult>.FromStore(ConflictResolutionStore, s_unsynchronized);

		Assert.AreSame(s_snapshot, delete.StoreResult?.Snapshot);
		Assert.AreEqual(DocumentDeleteOutcome.Deleted, delete.StoreResult?.Outcome);
		Assert.AreSame(s_failure, delete.StoreResult?.Failure);
		Assert.AreSame(s_snapshot, commit.StoreResult?.Snapshot);
		Assert.AreEqual(DocumentCommitOutcome.Committed, commit.StoreResult?.Outcome);
		Assert.AreSame(s_failure, commit.StoreResult?.Failure);
		Assert.AreSame(s_snapshot, reload.StoreResult?.Snapshot);
		Assert.AreEqual(DocumentReloadOutcome.Reloaded, reload.StoreResult?.Outcome);
		Assert.AreSame(s_failure, reload.StoreResult?.Failure);
		Assert.AreSame(s_snapshot, conflict.StoreResult?.Snapshot);
		Assert.AreEqual(DocumentConflictResolutionOutcome.ResolvedWithDisk, conflict.StoreResult?.Outcome);
		Assert.AreSame(s_failure, conflict.StoreResult?.Failure);
	}

	[TestMethod]
	public void ABlockedDocumentResult_ReportsTheBlockedSnapshotAndNoStoreResult()
	{
		var delete = DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>.Blocked(s_blockedSnapshot, s_blocked);
		var reload = DocumentViewCoordinatorDocumentResult<DocumentReloadResult>.Blocked(null, s_blocked);

		Assert.AreSame(s_blockedSnapshot, delete.BlockedSnapshot);
		Assert.IsNull(delete.StoreResult);
		Assert.IsNull(reload.BlockedSnapshot);
		Assert.IsNull(reload.StoreResult);
	}

	[TestMethod]
	public void ADirectoryResult_ReportsTheStoreSnapshotsWhenTheStoreWasReachedAndTheSourceSnapshotsWhenBlocked()
	{
		var renamed = DocumentViewCoordinatorDirectoryResult<DocumentDirectoryRenameResult>.FromStore(DirectoryRenameStore, s_unsynchronized);

		var deleted = DocumentViewCoordinatorDirectoryResult<DocumentDirectoryDeleteResult>.FromStore(DirectoryDeleteStore, s_unsynchronized);

		var blockedRename = DocumentViewCoordinatorDirectoryResult<DocumentDirectoryRenameResult>.Blocked([s_blockedSnapshot], s_blocked);
		var blockedDelete = DocumentViewCoordinatorDirectoryResult<DocumentDirectoryDeleteResult>.Blocked([s_blockedSnapshot], s_blocked);

		Assert.IsNotNull(renamed.StoreResult);
		Assert.IsNotNull(deleted.StoreResult);
		Assert.AreSame(s_snapshot, Assert.ContainsSingle(renamed.StoreResult.Snapshots));
		Assert.AreEqual(DocumentDirectoryRenameOutcome.Renamed, renamed.StoreResult.Outcome);
		Assert.IsEmpty(renamed.BlockedSnapshots);
		Assert.AreSame(s_snapshot, Assert.ContainsSingle(deleted.StoreResult.Snapshots));
		Assert.AreEqual(DocumentDirectoryDeleteOutcome.Deleted, deleted.StoreResult.Outcome);
		Assert.IsEmpty(deleted.BlockedSnapshots);
		Assert.AreSame(s_blockedSnapshot, Assert.ContainsSingle(blockedRename.BlockedSnapshots));
		Assert.IsNull(blockedRename.StoreResult);
		Assert.AreSame(s_blockedSnapshot, Assert.ContainsSingle(blockedDelete.BlockedSnapshots));
		Assert.IsNull(blockedDelete.StoreResult);
	}
}
