namespace Nickelony.Lsp.Client;

/// <summary>Names the feature whose results a server asks the client to request again.</summary>
public enum ServerRefreshKind
{
	/// <summary>Inlay hints, requested again after <c>workspace/inlayHint/refresh</c>.</summary>
	InlayHints,

	/// <summary>Code lenses, requested again after <c>workspace/codeLens/refresh</c>.</summary>
	CodeLenses,

	/// <summary>Inline values, requested again after <c>workspace/inlineValue/refresh</c>.</summary>
	InlineValues,
}
