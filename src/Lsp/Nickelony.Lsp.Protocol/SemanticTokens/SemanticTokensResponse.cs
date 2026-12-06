using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the typed top-level response of a full semantic token request.</summary>
/// <param name="Data">
/// The raw semantic token integer stream, or <see langword="null"/> when the server sent no stream.
/// </param>
public readonly record struct SemanticTokensResponse([property: JsonPropertyName("data")] int[]? Data)
{
	/// <summary>
	/// The id the server gave the token set, which a later delta request names as its previous result,
	/// or <see langword="null"/> for none.
	/// </summary>
	[JsonPropertyName("resultId")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? ResultId { get; init; }
}
