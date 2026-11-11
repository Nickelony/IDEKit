using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the parameters of a <c>textDocument/selectionRange</c> request.</summary>
/// <param name="TextDocument">The targeted document.</param>
/// <param name="Positions">The positions to answer a chain of enclosing ranges for.</param>
public readonly record struct SelectionRangeParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("positions")] IReadOnlyList<PositionPayload> Positions
);
