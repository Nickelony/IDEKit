using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents a protocol range payload with required start and end positions.</summary>
/// <param name="Start">The start position.</param>
/// <param name="End">The end position.</param>
/// <remarks>
/// <para>
/// The endpoints and their coordinates are required: a range that lacks any of them is a malformed payload and fails
/// deserialization when it is bound directly through its converter, instead of degrading into a partially valid range.
/// </para>
/// <para>
/// The hover, document-symbol, definition and prepare-rename readers read a missing or malformed end of a range member
/// as an empty range at its start, so an otherwise usable entry stays usable.
/// </para>
/// </remarks>
[JsonConverter(typeof(RangePayloadJsonConverter))]
public readonly record struct RangePayload(
	[property: JsonPropertyName("start")] PositionPayload Start,
	[property: JsonPropertyName("end")] PositionPayload End
)
{
	/// <summary>Whether the range ends before it starts.</summary>
	/// <remarks>
	/// A reversed range is malformed: it identifies no content, so a reader that maps it to a model range rejects
	/// it instead of reading it as the range between its endpoints.
	/// </remarks>
	public bool IsReversed => End < Start;
}
