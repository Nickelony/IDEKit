using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>The parameters of a <c>workspace/symbol</c> request.</summary>
/// <param name="Query">The text the server filters the symbols by; the matching rule is the server's own.</param>
/// <remarks>
/// A server that streams under <see cref="PartialResultToken"/> answers the request with an empty list, and a server
/// that ignores the token answers the whole list.
/// </remarks>
public readonly record struct WorkspaceSymbolParams([property: JsonPropertyName("query")] string Query)
{
	/// <summary>
	/// The token under which a server may send the symbols in <c>$/progress</c> notifications before its response,
	/// or <see langword="null"/> to ask for the whole answer in the response.
	/// </summary>
	/// <remarks>
	/// A host subscribes with <c>ILanguageServerClient.SubscribePartialResults&lt;TResult&gt;</c>
	/// under this token before it sends the request. Each batch reads as <see cref="WorkspaceSymbolResponse"/>,
	/// and <c>ProgressParams</c> does not carry it.
	/// </remarks>
	[JsonPropertyName("partialResultToken")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? PartialResultToken { get; init; }
}
