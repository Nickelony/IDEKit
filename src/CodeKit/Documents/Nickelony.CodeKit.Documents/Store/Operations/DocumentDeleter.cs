using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using static Nickelony.CodeKit.Documents.DocumentResultFactory;

namespace Nickelony.CodeKit.Documents;

/// <summary>Deletes a tracked document's file and stops tracking the document.</summary>
/// <remarks>
/// A delete publishes a delete reservation for the document before it starts, and releases the reservation
/// before its admission completes.
/// </remarks>
internal sealed class DocumentDeleter
{
	private readonly object _syncRoot;
	private readonly DocumentTracker _tracker;
	private readonly OperationGate _operationGate;
	private readonly AdmittedOperationRunner _runner;
	private readonly IDocumentFileSystem _fileSystem;

	/// <param name="syncRoot">The store's lock, which orders the tracked documents.</param>
	/// <param name="tracker">The tracker of the documents and the reservations.</param>
	/// <param name="operationGate">The gate that releases the reservation a delete published.</param>
	/// <param name="runner">The runner that admits each operation.</param>
	/// <param name="fileSystem">The file system that deletes the file.</param>
	internal DocumentDeleter(
		object syncRoot,
		DocumentTracker tracker,
		OperationGate operationGate,
		AdmittedOperationRunner runner,
		IDocumentFileSystem fileSystem
	)
	{
		_syncRoot = syncRoot;
		_tracker = tracker;
		_operationGate = operationGate;
		_runner = runner;
		_fileSystem = fileSystem;
	}

	/// <summary>Deletes a document's file and stops tracking the document.</summary>
	/// <param name="request">The delete request.</param>
	/// <param name="cancellationToken">A token that can cancel the delete.</param>
	/// <returns>The outcome and the snapshot of the document that was deleted.</returns>
	/// <exception cref="ArgumentNullException">The request names no document URI.</exception>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal Task<DocumentDeleteResult> DeleteAsync(DocumentDeleteRequest request, CancellationToken cancellationToken)
	{
		return _runner.RunAsync(
			new AdmittedOperationDescriptor<DocumentDeleteResult>
			{
				Identity = request.Identity,
				RequiresFile = true,
				PostGateSetup = document => _tracker.ReserveDelete(document),

				CreateRefusal = begin =>
					DocumentOutcomeConversion.ToFailureResult(
						begin,
						documentNotFound: DocumentDeleteOutcome.DocumentNotFound,
						staleDocumentInstance: DocumentDeleteOutcome.StaleDocumentInstance,
						staleDocument: DocumentDeleteOutcome.StaleDocument,
						notOnDisk: DocumentDeleteOutcome.NotOnDisk,
						operationInProgress: DocumentDeleteOutcome.OperationInProgress,
						factory: (outcome, snapshot) => CreateDeleteResult(request, outcome, snapshot)
					),

				ExecuteAsync = (operation, token) => RemoveAsync(request, operation, token),

				CreateCanceled = document =>
					CreateDeleteResult(request, DocumentDeleteOutcome.Canceled, CreateSnapshotUnderLock(_syncRoot, document)),

				CreateFaulted = (document, exception) =>
					CreateDeleteResult(
						request,
						outcome: DocumentDeleteOutcome.DeleteFailed,
						snapshot: CreateSnapshotUnderLock(_syncRoot, document),
						failure: new DocumentOperationFailure(DocumentOperationFailureCodes.DeleteFailed, exception.Message, exception)
					),

				Release = document => _operationGate.CompleteDelete(document),
			},

			cancellationToken
		);
	}

	private async Task<DocumentDeleteResult> RemoveAsync(
		DocumentDeleteRequest request,
		AdmittedOperation operation,
		CancellationToken cancellationToken
	)
	{
		LogicalDocument document = operation.Document;

		FileDeleteResult deletion = await _fileSystem
			.DeleteAsync(document.DocumentUri.GetFilePath(), request.ExpectedOnDiskStamp, cancellationToken)
			.ConfigureAwait(false);

		if (deletion.Outcome != FileDeleteOutcome.Deleted)
		{
			return CreateDeleteResult(
				request,

				outcome: deletion.Outcome == FileDeleteOutcome.ExternalFileConflict ? DocumentDeleteOutcome.ExternalFileConflict
					: deletion.Outcome == FileDeleteOutcome.Canceled ? DocumentDeleteOutcome.Canceled
					: DocumentDeleteOutcome.DeleteFailed,

				snapshot: CreateSnapshotUnderLock(_syncRoot, document),
				observedOnDiskStamp: deletion.ObservedOnDiskStamp,
				failure: deletion.Failure
			);
		}

		lock (_syncRoot)
		{
			_tracker.RemoveDocument(document.DocumentUri);

			return CreateDeleteResult(
				request,
				outcome: DocumentDeleteOutcome.Deleted,
				snapshot: operation.CapturedSnapshot,
				observedOnDiskStamp: deletion.ObservedOnDiskStamp
			);
		}
	}
}
