using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the answer to a <c>window/showDocument</c> request.</summary>
/// <param name="Success">Whether the client showed the document.</param>
public readonly record struct ShowDocumentResponse([property: JsonPropertyName("success")] bool Success);
