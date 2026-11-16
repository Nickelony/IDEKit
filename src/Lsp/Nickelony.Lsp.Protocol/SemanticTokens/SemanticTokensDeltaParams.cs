using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the payload of <c>textDocument/semanticTokens/full/delta</c>.</summary>
/// <param name="TextDocument">The document whose tokens are requested.</param>
/// <param name="PreviousResultId">
/// The result id of the token set the client holds, which the server computes its edits against.
/// </param>
public readonly record struct SemanticTokensDeltaParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("previousResultId")] string PreviousResultId
);
