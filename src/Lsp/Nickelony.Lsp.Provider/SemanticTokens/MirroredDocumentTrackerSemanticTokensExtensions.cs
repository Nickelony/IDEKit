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

	/// <summary>Returns the stamp of the text the cached semantic tokens were computed for.</summary>
	/// <param name="documents">The tracker of the documents.</param>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>The stamp that <see cref="GetStamp"/> gives the text, or <c>0</c> when no tokens are stored.</returns>
	internal static long GetSemanticTokensVersion(this MirroredDocumentTracker documents, DocumentUri documentUri)
	{
		int version = documents.ReadPayload<VersionFencedCache<SemanticToken>, int>(
			documentUri,
			slot: s_slot,
			read: static cache => cache.Version,
			fallbackValue: 0
		);

		return version > 0 ? documents.GetStamp(documentUri, version) : 0;
	}

	/// <summary>Returns the stamp that a semantic-token set computed for a tracked version carries.</summary>
	/// <param name="documents">The tracker of the documents.</param>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="version">The tracked version of the text the server computed the set for.</param>
	/// <returns>One more than the version the host stated for that text, or <c>0</c> when it stated none that a stamp can name.</returns>
	/// <remarks>
	/// The stamp is the host's version plus one, because <c>0</c> stands for a text without a number. A text the host
	/// stated no version for, a version older than the tracker remembers, a version below zero and the highest version a <see langword="long"/> holds
	/// have no stamp.
	/// </remarks>
	internal static long GetStamp(this MirroredDocumentTracker documents, DocumentUri documentUri, int version) =>
		StampOf(documents.GetHostVersion(documentUri, version));

	/// <summary>Stores semantic tokens computed for the tracked text, or for an earlier text the host numbered.</summary>
	/// <param name="documents">The tracker of the documents.</param>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="version">The tracked version of the text the server computed the tokens for.</param>
	/// <param name="semanticTokens">The semantic tokens to cache.</param>
	/// <returns><see langword="true"/> when the token set was stored; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// <para>
	/// A set for an earlier text is stored only when the host numbered that text, because the editor can then carry the set
	/// through the typing since; a set that no stamp names would color the text now as the earlier text.
	/// </para>
	/// <para>
	/// A document that is not tracked, such as a closed or renamed one, refuses every set, and the cache refuses a set older than the one it holds.
	/// </para>
	/// </remarks>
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
			accepts: state => DocumentVersionPolicy.IsPayloadCurrent(state.Version, version) || IsNumberedEarlierText(state, version),
			store: cache => cache.TryStore(version, semanticTokens)
		);
	}

	private static bool IsNumberedEarlierText(TrackedDocumentState state, int version) =>
		version > 0 && version < state.Version && StampOf(state.GetHostVersion(version)) > 0;

	private static long StampOf(long? hostVersion) => hostVersion is >= 0 and < long.MaxValue ? hostVersion.Value + 1 : 0;
}
