namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers whether the provider tracks a document, for a collaborator that is built before the tracker exists.
/// </summary>
/// <remarks>
/// The client hooks are built together with the client, which the provider takes
/// before it composes its tracker. The hooks ask this probe, and the provider attaches its tracker once the composition
/// has built it; until then the probe tracks no document.
/// </remarks>
internal sealed class TrackedDocumentProbe
{
	private volatile MirroredDocumentTracker? _documents;

	/// <summary>Binds the probe to the tracker it answers from.</summary>
	/// <param name="documents">The tracker of the documents the provider mirrors.</param>
	internal void Attach(MirroredDocumentTracker documents) => _documents = documents;

	/// <summary>Determines whether a document is currently tracked.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>
	/// <see langword="true"/> when a tracker is attached and tracks the document; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool IsTracked(DocumentUri documentUri) => _documents?.IsTracked(documentUri) == true;

	/// <summary>Returns the text the server holds for a document.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>
	/// The tracked content, or <see langword="null"/> when no tracker is attached or it does not track the document.
	/// </returns>
	internal string? TextOf(DocumentUri documentUri)
	{
		if (_documents is not { } documents)
			return null;

		return documents.TryGetContent(documentUri, out string? content) ? content : null;
	}
}
