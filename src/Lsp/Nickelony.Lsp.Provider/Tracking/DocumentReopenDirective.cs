namespace Nickelony.Lsp.Provider;

/// <summary>Describes the open that brings a restarted connection up to date with one tracked document.</summary>
/// <param name="Synchronization">The open notification to send.</param>
/// <param name="HostHoldsDocument">
/// Whether an open lease holds the document. A document that only request leases hold is the temporary open
/// of a document the host does not show, so the features refresh nothing for it.
/// </param>
internal readonly record struct DocumentReopenDirective(DocumentSynchronizationDirective Synchronization, bool HostHoldsDocument);
