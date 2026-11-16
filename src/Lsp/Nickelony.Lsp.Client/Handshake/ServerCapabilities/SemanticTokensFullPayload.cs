using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Represents the semantic tokens full capability advertised by the server.</summary>
/// <param name="IsSupported">Whether full semantic token requests are supported.</param>
[JsonConverter(typeof(SemanticTokensFullPayloadJsonConverter))]
internal readonly record struct SemanticTokensFullPayload(bool IsSupported)
{
	/// <summary>
	/// Whether the server answers <c>textDocument/semanticTokens/full/delta</c> with edits to a previous token set.
	/// </summary>
	internal bool Delta { get; init; }
}
