using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Documents;

/// <summary>Constructs document operation results and document snapshots.</summary>
internal static class DocumentResultFactory
{
	internal static DocumentSnapshot CreateSnapshot(LogicalDocument document)
	{
		return new DocumentSnapshot(
			DocumentKey: document.DocumentKey,
			DocumentUri: document.DocumentUri,
			DisplayName: document.DisplayName,
			Version: document.Version,
			PersistedVersion: document.PersistedVersion,
			IsDirty: document.IsDirty,
			Text: new StringTextSnapshot(document.Content),
			FileFormat: document.FileFormat,
			OnDiskStamp: document.OnDiskStamp
		);
	}

	// Snapshot creation reads several LogicalDocument fields that are mutated under the store lock.

	// Call sites that do not already hold the lock use this overload so a concurrent mutation cannot

	// produce a torn snapshot; the lock is re-entrant, so in-lock callers can use the plain factory.

	internal static DocumentSnapshot CreateSnapshotUnderLock(object syncRoot, LogicalDocument document)
	{
		lock (syncRoot)

			return CreateSnapshot(document);
	}

	internal static IReadOnlyList<DocumentSnapshot> CreateSnapshots(IEnumerable<LogicalDocument> documents)
	{
		// Snapshots are created under the store state lock; the explicit loop keeps the
		// state-sensitive paths free of the intermediate LINQ buffers a filter-order-project chain
		// would allocate.
		List<DocumentSnapshot> snapshots = [];

		foreach (LogicalDocument document in documents)
			snapshots.Add(CreateSnapshot(document));

		return snapshots;
	}

	internal static DocumentCommitResult CreateCommitResult(
		DocumentCommitRequest request,
		DocumentCommitOutcome outcome,
		DocumentSnapshot? snapshot,
		FileStamp? observedOnDiskStamp = null,
		DocumentOperationFailure? failure = null
	)
	{
		return new DocumentCommitResult(outcome, RequestedIdentity: request.Identity, snapshot, observedOnDiskStamp, failure);
	}

	internal static DocumentReloadResult CreateReloadResult(
		DocumentReloadRequest request,
		DocumentReloadOutcome outcome,
		DocumentSnapshot? snapshot,
		FileStamp? observedOnDiskStamp = null,
		DocumentOperationFailure? failure = null
	)
	{
		return new DocumentReloadResult(outcome, RequestedIdentity: request.Identity, snapshot, observedOnDiskStamp, failure);
	}

	internal static DocumentConflictResolutionResult CreateConflictResolutionResult(
		DocumentConflictResolutionRequest request,
		DocumentConflictResolutionOutcome outcome,
		DocumentSnapshot? snapshot,
		FileStamp? observedOnDiskStamp = null,
		DocumentOperationFailure? failure = null
	)
	{
		return new DocumentConflictResolutionResult(
			outcome,
			Mode: request.Mode,
			RequestedIdentity: request.Identity,
			snapshot,
			observedOnDiskStamp,
			failure
		);
	}

	internal static DocumentConflictResolutionResult CreateConflictResolutionFromCommit(
		DocumentConflictResolutionRequest request,
		DocumentCommitResult commitResult
	)
	{
		DocumentConflictResolutionOutcome outcome = commitResult.Outcome switch
		{
			DocumentCommitOutcome.Committed => DocumentConflictResolutionOutcome.ResolvedWithLogical,
			DocumentCommitOutcome.StaleDocument => DocumentConflictResolutionOutcome.StaleDocument,
			DocumentCommitOutcome.StaleDocumentInstance => DocumentConflictResolutionOutcome.StaleDocumentInstance,
			DocumentCommitOutcome.DocumentNotFound => DocumentConflictResolutionOutcome.DocumentNotFound,
			DocumentCommitOutcome.OperationInProgress => DocumentConflictResolutionOutcome.OperationInProgress,
			DocumentCommitOutcome.ExternalFileConflict => DocumentConflictResolutionOutcome.ExternalFileConflict,
			DocumentCommitOutcome.WriteFailed => DocumentConflictResolutionOutcome.WriteFailed,
			DocumentCommitOutcome.ReplacementStateUnknown => DocumentConflictResolutionOutcome.ReplacementStateUnknown,
			DocumentCommitOutcome.Canceled => DocumentConflictResolutionOutcome.Canceled,
			DocumentCommitOutcome.NotOnDisk => DocumentConflictResolutionOutcome.NotOnDisk,
			_ => DocumentConflictResolutionOutcome.WriteFailed,
		};

		return new DocumentConflictResolutionResult(
			outcome,
			Mode: request.Mode,
			RequestedIdentity: commitResult.RequestedIdentity,
			Snapshot: commitResult.Snapshot,
			ObservedOnDiskStamp: commitResult.ObservedOnDiskStamp,
			Failure: commitResult.Failure
		);
	}

	internal static DocumentMutationResult CreateMutationResult(
		DocumentReplaceRequest request,
		DocumentMutationOutcome outcome,
		DocumentSnapshot? snapshot
	)
	{
		return CreateMutationResultCore(request.Identity, outcome, snapshot);
	}

	internal static DocumentRenameResult CreateRenameResult(
		DocumentRenameRequest request,
		DocumentRenameOutcome outcome,
		DocumentSnapshot? snapshot,
		FileStamp? observedOnDiskStamp = null,
		DocumentOperationFailure? failure = null,
		string? leftoverPath = null
	)
	{
		return new DocumentRenameResult(outcome, RequestedIdentity: request.Identity, snapshot, observedOnDiskStamp, failure, leftoverPath);
	}

	internal static DocumentSaveAsResult CreateSaveAsResult(
		DocumentSaveAsRequest request,
		DocumentSaveAsOutcome outcome,
		DocumentSnapshot? snapshot,
		FileStamp? observedOnDiskStamp = null,
		DocumentOperationFailure? failure = null
	)
	{
		return new DocumentSaveAsResult(outcome, RequestedIdentity: request.Identity, snapshot, observedOnDiskStamp, failure);
	}

	internal static DocumentDeleteResult CreateDeleteResult(
		DocumentDeleteRequest request,
		DocumentDeleteOutcome outcome,
		DocumentSnapshot? snapshot,
		FileStamp? observedOnDiskStamp = null,
		DocumentOperationFailure? failure = null
	)
	{
		return new DocumentDeleteResult(outcome, RequestedIdentity: request.Identity, snapshot, observedOnDiskStamp, failure);
	}

	internal static DocumentReleaseResult CreateReleaseResult(
		DocumentReleaseRequest request,
		DocumentReleaseOutcome outcome,
		DocumentSnapshot? snapshot
	)
	{
		return new DocumentReleaseResult(outcome, RequestedIdentity: request.Identity, snapshot);
	}

	internal static DocumentDirectoryRenameResult CreateDirectoryRenameResult(
		DocumentDirectoryRenameRequest request,
		DocumentDirectoryRenameOutcome outcome,
		IReadOnlyList<DocumentSnapshot> snapshots,
		DocumentOperationFailure? failure = null,
		string? leftoverPath = null
	)
	{
		return new DocumentDirectoryRenameResult(
			outcome,
			SourceDirectoryPath: request.SourceDirectoryPath,
			DestinationDirectoryPath: request.DestinationDirectoryPath,
			snapshots,
			failure,
			leftoverPath
		);
	}

	internal static DocumentDirectoryDeleteResult CreateDirectoryDeleteResult(
		DocumentDirectoryDeleteRequest request,
		DocumentDirectoryDeleteOutcome outcome,
		IReadOnlyList<DocumentSnapshot> snapshots,
		DocumentOperationFailure? failure = null
	)
	{
		return new DocumentDirectoryDeleteResult(outcome, DirectoryPath: request.DirectoryPath, snapshots, failure);
	}

	internal static DocumentMutationResult CreateMutationResult(
		DocumentDiscardRequest request,
		DocumentMutationOutcome outcome,
		DocumentSnapshot? snapshot
	)
	{
		return CreateMutationResultCore(request.Identity, outcome, snapshot);
	}

	private static DocumentMutationResult CreateMutationResultCore(
		DocumentRequestIdentity identity,
		DocumentMutationOutcome outcome,
		DocumentSnapshot? snapshot
	)
	{
		return new DocumentMutationResult(outcome, identity, snapshot);
	}
}
