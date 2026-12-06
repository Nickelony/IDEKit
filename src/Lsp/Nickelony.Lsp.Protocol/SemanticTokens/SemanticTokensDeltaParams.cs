using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the payload of <c>textDocument/semanticTokens/full/delta</c>.</summary>
/// <param name="TextDocument">The document whose tokens are requested.</param>
/// <param name="PreviousResultId">
/// The <c>ResultId</c> of an earlier answer, which identifies the token set the client holds and which the server
/// computes its edits against; a stream without one cannot be asked for a delta.
/// </param>
public readonly record struct SemanticTokensDeltaParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("previousResultId")] string PreviousResultId
);
