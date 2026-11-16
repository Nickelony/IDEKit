using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents a <c>window/showDocument</c> request: a document or a resource that the server asks the client to show.
/// </summary>
/// <param name="Uri">The URI to show.</param>
/// <param name="External">
/// Whether the URI opens in an external program, such as a web browser, or <see langword="null"/> when the server
/// omitted it.
/// </param>
/// <param name="TakeFocus">
/// Whether the shown document takes the focus, or <see langword="null"/> when the server omitted it.
/// </param>
/// <param name="Selection">
/// The range to select in the document, or <see langword="null"/> when the server omitted it.
/// </param>
public readonly record struct ShowDocumentParams(
	[property: JsonPropertyName("uri")] string? Uri,
	[property: JsonPropertyName("external")] bool? External,
	[property: JsonPropertyName("takeFocus")] bool? TakeFocus,
	[property: JsonPropertyName("selection")] RangePayload? Selection
);

/// <summary>Represents the answer to a <c>window/showDocument</c> request.</summary>
/// <param name="Success">Whether the client showed the document.</param>
public readonly record struct ShowDocumentResponse([property: JsonPropertyName("success")] bool Success);
