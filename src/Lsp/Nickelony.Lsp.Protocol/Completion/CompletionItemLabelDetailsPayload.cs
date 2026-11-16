using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the additional label details of a completion item, shown beside its label.</summary>
/// <param name="Detail">
/// The text rendered directly after the label, such as a parameter list, or <see langword="null"/> when the server
/// sent none.
/// </param>
/// <param name="Description">
/// The text rendered after the detail, such as a type or a module path, or <see langword="null"/> when the server
/// sent none.
/// </param>
public readonly record struct CompletionItemLabelDetailsPayload(
	[property: JsonPropertyName("detail")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Detail = null,
	[property: JsonPropertyName("description")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Description = null
);
