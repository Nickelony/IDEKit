namespace Nickelony.Lsp.Provider;

/// <summary>
/// Marks the server mirror of a tracked document as stale after a failed send and announces it to the features.
/// </summary>
/// <remarks>
/// A send that fails across a connection boundary closes the tracked record, because the new session
/// never saw the document, so the next synchronization opens it. A send that a cancellation aborts on a live connection
/// leaves the record open with unknown content, because the server holds the document and may hold the change:
/// the next synchronization sends the whole text, and a close still sends <c>textDocument/didClose</c>.
/// </remarks>
internal static class TrackedSynchronization
{
	/// <summary>Marks one document's tracked state as closed on the server, and announces the invalidation.</summary>
	/// <remarks>
	/// Unlike <see cref="ProviderLifecycleCoordinator.MarkConnectionUnavailable"/> this only touches tracked state,
	/// so callers can run it while the per-document lane is still held. That keeps the invalidation
	/// ordered before any operation queued behind a failed send, which then observes the invalidated state and reopens
	/// the document instead of trusting a server copy that never received the change.
	/// </remarks>
	internal static void Invalidate(MirroredDocumentTracker documents, DocumentSignals signals, DocumentUri documentUri)
	{
		// Deliberately no cancellation of the latest update here: this runs while the update that failed still
		// holds the document's lane, and any still-pending update is the newest one for the document.
		// It waits for the failed update to complete, so it observes the invalidated state and reopens the
		// document; canceling it would drop that recovery.
		documents.InvalidateServerSynchronization(documentUri);
		signals.Invalidated(documentUri);
	}

	/// <summary>Marks the text the server holds for one document as unknown, and announces the invalidation.</summary>
	/// <remarks>
	/// The mark lands while the lane is held, as <see cref="Invalidate"/> does, so an operation queued
	/// behind the canceled send observes it.
	/// </remarks>
	internal static void MarkContentUnknown(MirroredDocumentTracker documents, DocumentSignals signals, DocumentUri documentUri)
	{
		documents.MarkServerContentUnknown(documentUri);
		signals.Invalidated(documentUri);
	}
}
