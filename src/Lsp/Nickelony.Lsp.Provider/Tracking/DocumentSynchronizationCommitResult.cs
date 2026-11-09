namespace Nickelony.Lsp.Provider;

/// <summary>Describes what a committed synchronization leaves the caller to send and to announce.</summary>
/// <param name="Directive">
/// The notification that brings the server copy up to date, or <see langword="null"/> when the server already holds the tracked text.
/// </param>
/// <param name="OpenedHeldDocument">
/// The document, when the commit took the first open lease of a record the server already holds with the same text,
/// so nothing is sent for it; otherwise, <see langword="null"/>. The record was mirrored for requests, which refresh nothing, so the host
/// has not seen the document refreshed.
/// </param>
internal readonly record struct DocumentSynchronizationCommitResult(DocumentSynchronizationDirective? Directive, MirroredDocumentSnapshot? OpenedHeldDocument = null);
