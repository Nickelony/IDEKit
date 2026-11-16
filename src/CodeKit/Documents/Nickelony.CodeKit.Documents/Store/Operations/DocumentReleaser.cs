using static Nickelony.CodeKit.Documents.DocumentResultFactory;

namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Stops the store from tracking a document that holds no unsaved changes and that no file operation holds.
/// </summary>
/// <remarks>
/// The release runs synchronously under the store lock and takes no disk gate. Like every other admission,
/// the identity of the request must match the tracked instance and version. A document whose disk
/// gate is held reports <see cref="DocumentReleaseOutcome.OperationInProgress"/>, because every file
/// operation and every folder operation that covers the document holds the gate. Replacements run under the same lock,
/// so a replacement that ran first has made the document dirty or advanced its version.
/// </remarks>
internal sealed class DocumentReleaser
{
	private readonly object _syncRoot;
	private readonly DocumentTracker _tracker;
	private readonly OperationGate _operationGate;

	/// <param name="syncRoot">The store's lock, which orders the tracked documents.</param>
	/// <param name="tracker">The tracker of the documents.</param>
	/// <param name="operationGate">The gate that reports whether the store began stopping.</param>
	internal DocumentReleaser(object syncRoot, DocumentTracker tracker, OperationGate operationGate)
	{
		_syncRoot = syncRoot;
		_tracker = tracker;
		_operationGate = operationGate;
	}

	/// <summary>
	/// Stops tracking the document the request names, unless the request is stale or the document is held
	/// or has unsaved changes.
	/// </summary>
	/// <param name="request">The release request.</param>
	/// <returns>
	/// The outcome and, unless the document was not found, the snapshot of the document, taken before the removal
	/// when the document was released.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal DocumentReleaseResult Release(DocumentReleaseRequest request)
	{
		lock (_syncRoot)
		{
			_operationGate.ThrowIfStopping();

			if (!_tracker.TryGetDocument(request.Identity.DocumentUri, out LogicalDocument? document))
				return CreateReleaseResult(request, DocumentReleaseOutcome.DocumentNotFound, null);

			if (document.DocumentKey != request.Identity.DocumentKey)
				return CreateReleaseResult(request, DocumentReleaseOutcome.StaleDocumentInstance, CreateSnapshot(document));

			if (document.Version != request.Identity.Version)
				return CreateReleaseResult(request, DocumentReleaseOutcome.StaleDocument, CreateSnapshot(document));

			// Gate transitions happen under the state lock, so the gate's count is an exact probe. A delete holds the gate from its
			// admission to its completion, and a folder operation holds the gate of every tracked descendant.
			if (document.DiskOperationGate.CurrentCount == 0)
				return CreateReleaseResult(request, DocumentReleaseOutcome.OperationInProgress, CreateSnapshot(document));

			DocumentSnapshot snapshot = CreateSnapshot(document);

			if (document.IsDirty)
				return CreateReleaseResult(request, DocumentReleaseOutcome.UnsavedChanges, snapshot);

			_tracker.RemoveDocument(document.DocumentUri);

			return CreateReleaseResult(request, DocumentReleaseOutcome.Released, snapshot);
		}
	}
}
