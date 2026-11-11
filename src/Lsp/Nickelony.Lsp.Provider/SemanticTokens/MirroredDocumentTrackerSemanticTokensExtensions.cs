namespace Nickelony.Lsp.Provider;

/// <summary>Reads and stores the semantic tokens a server published for the documents of a <see cref="MirroredDocumentTracker"/>.</summary>
internal static class MirroredDocumentTrackerSemanticTokensExtensions
{
	private static readonly PayloadSlot<VersionFencedCache<SemanticToken>> s_slot = new();

	/// <summary>Returns the cached semantic tokens for the specified document.</summary>
	/// <param name="documents">The tracker of the documents.</param>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>The cached semantic tokens, or an empty list when none are stored.</returns>
	internal static IReadOnlyList<SemanticToken> GetSemanticTokens(this MirroredDocumentTracker documents, DocumentUri documentUri)
	{
		return documents.ReadPayload<VersionFencedCache<SemanticToken>, IReadOnlyList<SemanticToken>>(
			documentUri,
			slot: s_slot,
			read: static cache => cache.Items,
			fallbackValue: []
		);
	}

	/// <summary>Returns the document version the cached semantic tokens were computed for.</summary>
	/// <param name="documents">The tracker of the documents.</param>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>The version, or <c>0</c> when none are stored.</returns>
	internal static int GetSemanticTokensVersion(this MirroredDocumentTracker documents, DocumentUri documentUri)
	{
		return documents.ReadPayload<VersionFencedCache<SemanticToken>, int>(
			documentUri,
			slot: s_slot,
			read: static cache => cache.Version,
			fallbackValue: 0
		);
	}

	/// <summary>Stores semantic tokens when they are not stale for the tracked document version.</summary>
	/// <param name="documents">The tracker of the documents.</param>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="version">The document version associated with the tokens.</param>
	/// <param name="semanticTokens">The semantic tokens to cache.</param>
	/// <returns><see langword="true"/> when the token set was stored; otherwise, <see langword="false"/>.</returns>
	internal static bool TryStoreSemanticTokens(
		this MirroredDocumentTracker documents,
		DocumentUri documentUri,
		int version,
		IReadOnlyList<SemanticToken> semanticTokens
	)
	{
		return documents.TryStorePayload(
			documentUri,
			slot: s_slot,
			expectedDocumentVersion: version,
			store: cache => cache.TryStore(version, semanticTokens)
		);
	}
}
