using static Nickelony.CodeKit.Documents.DocumentResultFactory;

namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Stops the store from tracking a document that holds no unsaved changes, or whose request discards them, and that no
/// file operation holds.
/// </summary>
/// <remarks>
/// The close runs synchronously under the store lock and takes no disk gate. Like every other admission,
/// the identity of the request must match the tracked instance and version. A document whose disk
/// gate is held reports <see cref="DocumentCloseOutcome.OperationInProgress"/>, because every file
/// operation and every folder operation that covers the document holds the gate. Replacements run under the same lock,
/// so a replacement that ran first has made the document dirty or advanced its version.
/// </remarks>
internal sealed class DocumentCloser
{
	private readonly object _syncRoot;
	private readonly DocumentTracker _tracker;
	private readonly OperationGate _operationGate;

	/// <param name="syncRoot">The store's lock, which orders the tracked documents.</param>
	/// <param name="tracker">The tracker of the documents.</param>
	/// <param name="operationGate">The gate that reports whether the store began stopping.</param>
	internal DocumentCloser(object syncRoot, DocumentTracker tracker, OperationGate operationGate)
	{
		_syncRoot = syncRoot;
		_tracker = tracker;
		_operationGate = operationGate;
	}

	/// <summary>
	/// Stops tracking the document the request names, unless the request is stale or the document is held
	/// or has unsaved changes that the request does not discard.
	/// </summary>
	/// <param name="request">The close request.</param>
	/// <returns>
	/// The outcome and, unless the document was not found, the snapshot of the document, taken before the removal
	/// when the document was closed.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal DocumentCloseResult Close(DocumentCloseRequest request)
	{
		lock (_syncRoot)
		{
			_operationGate.ThrowIfStopping();

			if (!_tracker.TryGetDocument(request.Identity.DocumentUri, out LogicalDocument? document))
				return CreateCloseResult(request, DocumentCloseOutcome.DocumentNotFound, null);

			if (document.DocumentKey != request.Identity.DocumentKey)
				return CreateCloseResult(request, DocumentCloseOutcome.StaleInstance, CreateSnapshot(document));

			if (document.Version != request.Identity.Version)
				return CreateCloseResult(request, DocumentCloseOutcome.StaleVersion, CreateSnapshot(document));

			// Gate transitions happen under the state lock, so the gate's count is an exact probe. A delete holds the gate from its
			// admission to its completion, and a folder operation holds the gate of every tracked descendant.
			if (document.DiskOperationGate.CurrentCount == 0)
				return CreateCloseResult(request, DocumentCloseOutcome.OperationInProgress, CreateSnapshot(document));

			DocumentSnapshot snapshot = CreateSnapshot(document);

			if (document.IsDirty && !request.DiscardUnsavedChanges)
				return CreateCloseResult(request, DocumentCloseOutcome.UnsavedChanges, snapshot);

			_tracker.RemoveDocument(document.DocumentUri);

			return CreateCloseResult(request, DocumentCloseOutcome.Closed, snapshot);
		}
	}
}
