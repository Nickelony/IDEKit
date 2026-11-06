using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>The parameters of a <c>textDocument/foldingRange</c> request.</summary>
public readonly record struct FoldingRangeParams([property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument);
