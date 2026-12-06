using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents a <c>window/showDocument</c> request: a document or a resource that the server asks the client to show.
/// </summary>
/// <param name="Uri">
/// The URI to show, or <see langword="null"/> when the server omitted it, which the specification forbids;
/// the Client answers such a request as not shown, without calling the <c>ShowDocumentAsync</c> hook.
/// </param>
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
