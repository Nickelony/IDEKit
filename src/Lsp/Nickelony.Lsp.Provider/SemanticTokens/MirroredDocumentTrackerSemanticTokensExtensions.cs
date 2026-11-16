namespace Nickelony.Lsp.Provider;

/// <summary>
/// Reads and stores the semantic tokens a server published for the documents
/// of a <see cref="MirroredDocumentTracker"/>.
/// </summary>
internal static class MirroredDocumentTrackerSemanticTokensExtensions
{
	private static readonly PayloadSlot<VersionFencedCache<SemanticToken>> s_slot = new();

	/// <summary>
	/// Returns the cached semantic tokens of a document with the host's version of the text they were computed for.
	/// </summary>
	/// <param name="documents">The tracker of the documents.</param>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>The cached set, or an empty set without a version when none is stored.</returns>
	/// <remarks>
	/// The tokens and their tracked version come from one read of the cache, so they always belong together.
	/// </remarks>
	internal static SemanticTokensSnapshot GetSemanticTokens(this MirroredDocumentTracker documents, DocumentUri documentUri)
	{
		(IReadOnlyList<SemanticToken> items, int version) = documents.ReadPayload<
			VersionFencedCache<SemanticToken>,
			(IReadOnlyList<SemanticToken> Items, int Version)
		>(documentUri, slot: s_slot, read: static cache => cache.Current, fallbackValue: ([], 0));

		return new SemanticTokensSnapshot(items, version > 0 ? documents.GetVersionNumber(documentUri, version) : null);
	}

	/// <summary>
	/// Returns the number the host gave the text that a semantic-token set computed for a tracked version describes.
	/// </summary>
	/// <param name="documents">The tracker of the documents.</param>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="version">The tracked version of the text the server computed the set for.</param>
	/// <returns>
	/// The version the host stated for that text, or <see langword="null"/> when it stated none that a version
	/// can name.
	/// </returns>
	/// <remarks>
	/// A text the host stated no version for, a version older than the tracker remembers and a version below zero
	/// have no number.
	/// </remarks>
	internal static long? GetVersionNumber(this MirroredDocumentTracker documents, DocumentUri documentUri, int version) =>
		NumberOf(documents.GetHostVersion(documentUri, version));

	/// <summary>
	/// Stores semantic tokens computed for the tracked text, or for an earlier text the host numbered.
	/// </summary>
	/// <param name="documents">The tracker of the documents.</param>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="version">The tracked version of the text the server computed the tokens for.</param>
	/// <param name="semanticTokens">The semantic tokens to cache.</param>
	/// <returns><see langword="true"/> when the token set was stored; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// <para>
	/// A set for an earlier text is stored only when the host numbered that text, because the editor can then carry
	/// the set through the typing since; a set that no number names would color the text now as the earlier text.
	/// </para>
	/// <para>
	/// A document that is not tracked, such as a closed or renamed one, refuses every set, and the cache refuses a set
	/// older than the one it holds.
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
		version > 0 && version < state.Version && NumberOf(state.GetHostVersion(version)) is not null;

	private static long? NumberOf(long? hostVersion) => hostVersion is >= 0 ? hostVersion : null;
}
