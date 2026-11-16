namespace Nickelony.Lsp.Provider;

/// <summary>Describes what a committed synchronization leaves the caller to send and to announce.</summary>
/// <param name="Directive">
/// The notification that brings the server copy up to date, or <see langword="null"/> when the server already holds
/// the tracked text.
/// </param>
/// <param name="OpenedHeldDocument">
/// The document, when the commit took the first open lease of a record whose server copy is open and already holds
/// the same text, so nothing is sent for it; otherwise, <see langword="null"/>.
/// </param>
/// <remarks>
/// The host has not seen such a document refreshed, whether only a request holds the record,
/// nothing holds it, or a deferred close had released its last open lease.
/// </remarks>
internal readonly record struct DocumentSynchronizationCommitResult(
	DocumentSynchronizationDirective? Directive,
	MirroredDocumentSnapshot? OpenedHeldDocument = null
);
