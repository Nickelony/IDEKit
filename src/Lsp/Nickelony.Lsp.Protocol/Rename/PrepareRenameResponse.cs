using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the answer of <c>textDocument/prepareRename</c>.</summary>
/// <remarks>
/// <para>
/// The wire result is <c>Range | { range, placeholder } | { defaultBehavior }</c>. A bare range
/// reads as <see cref="Range"/> alone, a range with a placeholder reads as both, and <c>defaultBehavior</c> reads
/// as <see cref="DefaultBehavior"/> with neither. A payload of none of these shapes reads as a response with no range
/// and no default behavior. A JSON <see langword="null"/> result deserializes to a <see langword="null"/> response.
/// </para>
/// <para>
/// A response with no <see cref="Range"/> and <see cref="DefaultBehavior"/> <see langword="false"/>, like a JSON
/// <see langword="null"/> result, means that nothing can be renamed at the position. With
/// <see cref="DefaultBehavior"/> set, the client computes the range and the placeholder, and <see cref="Range"/> and
/// <see cref="Placeholder"/> are <see langword="null"/>.
/// </para>
/// <para>
/// Writing emits
/// the shape the members select: the <c>range</c> and <c>placeholder</c> object when both are set, a bare range
/// when only <see cref="Range"/> is, and <c>{ "defaultBehavior": true }</c> when <see cref="DefaultBehavior"/> is set.
/// </para>
/// </remarks>
[JsonConverter(typeof(PrepareRenameResponseJsonConverter))]
public sealed record PrepareRenameResponse
{
	/// <summary>
	/// The range of the symbol to rename, or <see langword="null"/> when the server did not state one.
	/// </summary>
	public RangePayload? Range { get; init; }

	/// <summary>The text to show in the rename prompt, or <see langword="null"/> when the server stated none.</summary>
	public string? Placeholder { get; init; }

	/// <summary>
	/// Whether the server asks the client to compute the range and the placeholder itself.
	/// </summary>
	public bool DefaultBehavior { get; init; }
}
