using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>The parameters of a <c>workspace/symbol</c> request.</summary>
/// <param name="Query">The text the server filters the symbols by; the matching rule is the server's own.</param>
/// <param name="PartialResultToken">
/// The token under which a server may send the symbols in <c>$/progress</c> notifications before its response, or <see langword="null"/> to ask
/// for the whole answer in the response.
/// </param>
/// <remarks>
/// A server that streams under the token answers the request with an empty list, and a server that ignores the token answers the whole list.
/// </remarks>
public readonly record struct WorkspaceSymbolParams(
	[property: JsonPropertyName("query")] string Query,
	[property: JsonPropertyName("partialResultToken"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PartialResultToken = null
);
