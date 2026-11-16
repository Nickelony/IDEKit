using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents one callee of an item, as <c>callHierarchy/outgoingCalls</c> returns it.</summary>
/// <param name="To">The item that is called, or <see langword="null"/> when the server sent none.</param>
/// <param name="FromRanges">
/// The ranges of the calls inside the document of the item that was expanded, or <see langword="null"/> when the server
/// sent none.
/// </param>
public sealed record CallHierarchyOutgoingCallPayload(
	[property: JsonPropertyName("to")] HierarchyItemPayload? To,
	[property: JsonPropertyName("fromRanges")] IReadOnlyList<RangePayload>? FromRanges
);
