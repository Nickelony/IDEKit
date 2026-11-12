using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the identity of the last report a client holds for one document.</summary>
/// <param name="Uri">The URI of the document.</param>
/// <param name="Value">The <c>resultId</c> that the last report of the document carried.</param>
public readonly record struct PreviousResultIdPayload(
	[property: JsonPropertyName("uri")] string Uri,
	[property: JsonPropertyName("value")] string Value
);
