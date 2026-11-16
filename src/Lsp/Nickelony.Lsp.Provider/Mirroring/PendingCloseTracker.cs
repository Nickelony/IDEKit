using System.Collections.Concurrent;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Remembers the documents whose close arrived while a temporary request lease still kept them tracked.
/// </summary>
/// <remarks>
/// <para>
/// The marker lets the lease's release complete the close, so the server copy does not stay open indefinitely.
/// Each member is safe on its own, but a claim and the re-mark that follows it are two calls, so a caller runs
/// them inside the document's lane to keep other flows for the same document out between them.
/// </para>
/// <para>
/// Documents are compared under the document identity of the provider options.
/// </para>
/// </remarks>
internal sealed class PendingCloseTracker(LanguageServerFeatureProviderOptions? options = null)
{
	private readonly ConcurrentDictionary<DocumentUri, byte> _pendingDocuments = new(
		LanguageServerFeatureProviderOptions.DocumentIdentityOf(options).Comparer
	);

	/// <summary>Marks the document's close as pending until a request release completes it.</summary>
	/// <param name="documentUri">The document.</param>
	internal void MarkPending(DocumentUri documentUri) => _pendingDocuments[documentUri] = 0;

	/// <summary>Determines whether a close is pending for the document.</summary>
	/// <param name="documentUri">The document.</param>
	internal bool IsPending(DocumentUri documentUri) => _pendingDocuments.ContainsKey(documentUri);

	/// <summary>Forgets a pending close because the document was opened again, trimmed, or closed on its own.</summary>
	/// <param name="documentUri">The document.</param>
	internal void Cancel(DocumentUri documentUri) => _pendingDocuments.TryRemove(documentUri, out _);

	/// <summary>Takes the pending close of a document so the caller can complete it.</summary>
	/// <param name="documentUri">The document.</param>
	/// <returns>
	/// <see langword="true"/> when a close was pending
	/// and is now the caller's to complete; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// A caller that cannot complete the close yet marks it pending again.
	/// </remarks>
	internal bool TryClaim(DocumentUri documentUri) => _pendingDocuments.TryRemove(documentUri, out _);

	/// <summary>
	/// Renames a pending close to the document's new URI, so the eventual request release still completes it.
	/// </summary>
	/// <param name="oldDocumentUri">The URI the document left.</param>
	/// <param name="newDocumentUri">The URI the document took.</param>
	internal void Rename(DocumentUri oldDocumentUri, DocumentUri newDocumentUri)
	{
		if (_pendingDocuments.TryRemove(oldDocumentUri, out _))
			_pendingDocuments[newDocumentUri] = 0;
	}
}
