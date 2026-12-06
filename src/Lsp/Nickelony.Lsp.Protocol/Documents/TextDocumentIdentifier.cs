using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Identifies a text document by its URI in the protocol.</summary>
/// <param name="Uri">The URI of the document, in the form the protocol writes.</param>
public readonly record struct TextDocumentIdentifier([property: JsonPropertyName("uri")] string Uri);
