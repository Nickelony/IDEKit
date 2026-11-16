namespace Nickelony.Lsp.Client;

/// <summary>Names the feature whose results a server asks the client to request again.</summary>
/// <remarks>
/// The enum can grow as the protocol adds a feature that a server asks the client to refresh,
/// such as the folding ranges, so a host that switches over it keeps a default branch.
/// </remarks>
public enum ServerRefreshKind
{
	/// <summary>Inlay hints, requested again after <c>workspace/inlayHint/refresh</c>.</summary>
	InlayHints,

	/// <summary>Code lenses, requested again after <c>workspace/codeLens/refresh</c>.</summary>
	CodeLenses,

	/// <summary>Inline values, requested again after <c>workspace/inlineValue/refresh</c>.</summary>
	InlineValues,

	/// <summary>
	/// Semantic tokens, requested again after <c>workspace/semanticTokens/refresh</c> or a dynamic registration
	/// of the feature.
	/// </summary>
	SemanticTokens,

	/// <summary>
	/// Pull diagnostics, requested again after <c>workspace/diagnostic/refresh</c> or a dynamic registration
	/// of the feature.
	/// </summary>
	Diagnostics,
}
