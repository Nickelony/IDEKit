using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents one caller of an item, as <c>callHierarchy/incomingCalls</c> returns it.</summary>
/// <param name="From">The item that makes the calls, or <see langword="null"/> when the server sent none.</param>
/// <param name="FromRanges">
/// The ranges of the calls inside the document of <paramref name="From"/>, or <see langword="null"/> when the server
/// sent none.
/// </param>
public sealed record CallHierarchyIncomingCallPayload(
	[property: JsonPropertyName("from")] HierarchyItemPayload? From,
	[property: JsonPropertyName("fromRanges")] IReadOnlyList<RangePayload>? FromRanges
);
