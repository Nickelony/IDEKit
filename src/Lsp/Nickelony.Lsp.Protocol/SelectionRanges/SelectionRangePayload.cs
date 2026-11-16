using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents one step of the chain of ranges that enclose a position, from the innermost range outward.
/// </summary>
/// <param name="Range">The range of the step.</param>
/// <param name="Parent">The next enclosing range, or <see langword="null"/> for the outermost.</param>
/// <remarks>
/// <paramref name="Range"/> stays nullable although LSP marks it required, so a missing member does not fail
/// deserialization of an entire response. Hosts treat a step without a range as the end of the chain.
/// </remarks>
public sealed record SelectionRangePayload(
	[property: JsonPropertyName("range")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RangePayload? Range,

	[property: JsonPropertyName("parent")]
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
		SelectionRangePayload? Parent = null
);
