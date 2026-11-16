namespace Nickelony.Lsp.Provider;

/// <summary>
/// The reactions of the features that consume what a <see cref="MirroredDocumentSynchronizer"/> did to a document.
/// </summary>
/// <param name="Synchronized">
/// Reacts to a document the server
/// now holds in its current state, so a feature starts its refresh for it. The kind says what the server received:
/// <see cref="DocumentSynchronizationKind.Open"/> for a document it did not hold before, such as an open,
/// a restart replay or a rename, and <see cref="DocumentSynchronizationKind.Change"/> for new content
/// of a document it held. The host's first open lease on a document the server already holds with the same text,
/// such as one a request mirrored, carries <see cref="DocumentSynchronizationKind.Open"/> too, although the server
/// needed nothing.
/// </param>
/// <param name="Invalidated">
/// Reacts to a document whose provider-side state moved on from what the work in flight was issued for, so a feature
/// cancels that work.
/// </param>
/// <param name="Renamed">
/// Reacts to a document that is renamed to a new URI, so a feature announces the state it renamed with the document.
/// </param>
/// <param name="DiagnosticsDropped">
/// Reacts to a document whose record closed while it held diagnostics, so the host that lists them from the events
/// learns that the document holds none; the argument is the URI the host used for the document.
/// </param>
/// <remarks>
/// The provider that composes the features decides the order in which they react inside each signal.
/// </remarks>
internal sealed record DocumentSignals(
	Action<MirroredDocumentSnapshot, DocumentSynchronizationKind> Synchronized,
	Action<DocumentUri> Invalidated,
	Action<DocumentUri> Renamed,
	Action<DocumentUri> DiagnosticsDropped
);
