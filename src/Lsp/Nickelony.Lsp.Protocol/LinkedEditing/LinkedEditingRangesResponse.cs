using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the ranges that a <c>textDocument/linkedEditingRange</c> request answers.</summary>
/// <remarks>
/// <see cref="Ranges"/> stays nullable although LSP marks it required, so a missing member does not fail
/// deserialization of an entire response.
/// </remarks>
public sealed record LinkedEditingRangesResponse
{
	/// <summary>
	/// The ranges whose content changes together, or <see langword="null"/> when the server sent none.
	/// </summary>
	[JsonPropertyName("ranges")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyList<RangePayload>? Ranges { get; init; }

	/// <summary>
	/// A regular expression that the content of a range has to match to stay linked,
	/// or <see langword="null"/> when the server sent none.
	/// </summary>
	[JsonPropertyName("wordPattern")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? WordPattern { get; init; }
}
