using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>The parameters of a <c>textDocument/codeLens</c> request.</summary>
public readonly record struct CodeLensParams([property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument);
