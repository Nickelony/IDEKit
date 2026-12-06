using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents one occurrence of the symbol at the position of a <c>textDocument/documentHighlight</c> request.
/// </summary>
/// <param name="Range">The range of the occurrence.</param>
/// <param name="Kind">
/// The kind of the occurrence, or <see langword="null"/> when the server named none. An unknown protocol value stays
/// representable as an unnamed <see cref="DocumentHighlightKind"/> value.
/// </param>
/// <remarks>
/// <paramref name="Range"/> stays nullable although LSP marks it required, so a missing member does not fail
/// deserialization of an entire response. Hosts treat an occurrence without a range as unusable.
/// </remarks>
public readonly record struct DocumentHighlightPayload(
	[property: JsonPropertyName("range")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RangePayload? Range,
	[property: JsonPropertyName("kind")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DocumentHighlightKind? Kind = null
);
