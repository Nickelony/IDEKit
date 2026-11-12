namespace Nickelony.Lsp.Client;

/// <summary>Names the features whose results a server asks the client to request again.</summary>
[Flags]
public enum ServerRefreshKinds
{
	/// <summary>No feature.</summary>
	None = 0,

	/// <summary>Inlay hints, requested again after <c>workspace/inlayHint/refresh</c>.</summary>
	InlayHints = 1,

	/// <summary>Code lenses, requested again after <c>workspace/codeLens/refresh</c>.</summary>
	CodeLenses = 2,

	/// <summary>Inline values, requested again after <c>workspace/inlineValue/refresh</c>.</summary>
	InlineValues = 4,
}
