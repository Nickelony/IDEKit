using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;
using static Nickelony.CodeKit.Documents.DocumentResultFactory;

namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Replaces the logical content of a tracked document, or discards it in favor of the persisted content.
/// </summary>
/// <remarks>
/// Both members run synchronously under the store lock and take no disk gate: a replace is refused only while a delete
/// is in flight, and a discard is refused while any file operation holds the document's gate.
/// </remarks>
internal sealed class LogicalContentReplacer
{
	private readonly object _syncRoot;
	private readonly DocumentTracker _tracker;
	private readonly OperationGate _operationGate;

	/// <param name="syncRoot">The store's lock, which orders the tracked documents.</param>
	/// <param name="tracker">The tracker of the documents and the delete reservations.</param>
	/// <param name="operationGate">The gate that reports whether the store began stopping.</param>
	internal LogicalContentReplacer(object syncRoot, DocumentTracker tracker, OperationGate operationGate)
	{
		_syncRoot = syncRoot;
		_tracker = tracker;
		_operationGate = operationGate;
	}

	/// <summary>Replaces the logical content and format of the document the request names.</summary>
	/// <param name="request">The replace request.</param>
	/// <returns>The outcome and the snapshot of the document after the replace.</returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	/// <exception cref="ArgumentException">
	/// The format has a byte-order mark that its encoding does not support.
	/// </exception>
	internal DocumentMutationResult Replace(DocumentReplaceRequest request)
	{
		// The shared codec validation rejects a format that the encoding cannot write, such as a byte-order mark for an encoding that
		// has none, so a format that cannot be written never reaches the tracked document, where every later commit would fail.
		TextFileCodec.ValidateBom(request.FileFormat.Encoding, request.FileFormat.HasBom, "request.FileFormat");

		lock (_syncRoot)
		{
			_operationGate.ThrowIfStopping();

			if (!_tracker.TryGetDocument(request.Identity.DocumentUri, out LogicalDocument? document))
				return CreateMutationResult(request, DocumentMutationOutcome.DocumentNotFound, null);

			if (document.DocumentKey != request.Identity.DocumentKey)
				return CreateMutationResult(request, DocumentMutationOutcome.StaleDocumentInstance, CreateSnapshot(document));

			if (document.Version != request.Identity.Version)
				return CreateMutationResult(request, DocumentMutationOutcome.StaleDocument, CreateSnapshot(document));

			if (_tracker.IsDeleteActive(document))
				return CreateMutationResult(request, DocumentMutationOutcome.OperationInProgress, CreateSnapshot(document));

			if (string.Equals(document.Content, request.Content, StringComparison.Ordinal) && document.FileFormat == request.FileFormat)
				return CreateMutationResult(request, DocumentMutationOutcome.NoChange, CreateSnapshot(document));

			document.ReplaceContent(request.Content, request.FileFormat);

			return CreateMutationResult(request, DocumentMutationOutcome.Changed, CreateSnapshot(document));
		}
	}

	/// <summary>Restores the persisted content and format of the document the request names.</summary>
	/// <param name="request">The discard request.</param>
	/// <returns>The outcome and the snapshot of the document after the discard.</returns>
	/// <exception cref="ObjectDisposedException">The store began stopping.</exception>
	internal DocumentMutationResult Discard(DocumentDiscardRequest request)
	{
		lock (_syncRoot)
		{
			_operationGate.ThrowIfStopping();

			if (!_tracker.TryGetDocument(request.Identity.DocumentUri, out LogicalDocument? document))
				return CreateMutationResult(request, DocumentMutationOutcome.DocumentNotFound, null);

			if (document.DocumentKey != request.Identity.DocumentKey)
				return CreateMutationResult(request, DocumentMutationOutcome.StaleDocumentInstance, CreateSnapshot(document));

			if (document.Version != request.Identity.Version)
				return CreateMutationResult(request, DocumentMutationOutcome.StaleDocument, CreateSnapshot(document));

			// Gate transitions happen under the state lock, so the gate's count is an exact probe and
			// the gate does not need to be acquired and released to observe it.
			if (document.DiskOperationGate.CurrentCount == 0)
				return CreateMutationResult(request, DocumentMutationOutcome.OperationInProgress, CreateSnapshot(document));

			if (!document.IsDirty)
				return CreateMutationResult(request, DocumentMutationOutcome.NoChange, CreateSnapshot(document));

			document.DiscardChanges();

			return CreateMutationResult(request, DocumentMutationOutcome.Changed, CreateSnapshot(document));
		}
	}
}
