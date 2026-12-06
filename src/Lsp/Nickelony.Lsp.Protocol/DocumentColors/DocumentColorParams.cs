using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>The parameters of a <c>textDocument/documentColor</c> request.</summary>
/// <param name="TextDocument">The targeted document.</param>
public readonly record struct DocumentColorParams([property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument);
