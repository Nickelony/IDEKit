using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents one inline value, as <c>textDocument/inlineValue</c> returns it.</summary>
/// <remarks>
/// <para>
/// LSP lists three shapes under one array, and none of them carries a discriminator. An entry with <see cref="Text"/>
/// is a text value, an entry with <see cref="CaseSensitiveLookup"/> is a variable lookup, and any other entry
/// is an evaluatable expression.
/// </para>
/// <para>
/// The members stay nullable although LSP marks some of them required, so a missing member does not fail
/// deserialization of an entire response. Hosts treat an entry without a <see cref="Range"/> as unusable.
/// </para>
/// </remarks>
public sealed record InlineValuePayload
{
	/// <summary>
	/// The range of the text the value belongs to, or <see langword="null"/> when the server sent none.
	/// </summary>
	[JsonPropertyName("range")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public RangePayload? Range { get; init; }

	/// <summary>The text to show, which only a text value has.</summary>
	[JsonPropertyName("text")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Text { get; init; }

	/// <summary>
	/// The name of the variable to look up, which a variable lookup leaves out to name the text of its range.
	/// </summary>
	[JsonPropertyName("variableName")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? VariableName { get; init; }

	/// <summary>Whether the lookup distinguishes letter case, which only a variable lookup has.</summary>
	[JsonPropertyName("caseSensitiveLookup")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public bool? CaseSensitiveLookup { get; init; }

	/// <summary>
	/// The expression to evaluate, which an evaluatable expression leaves out to name the text of its range.
	/// </summary>
	[JsonPropertyName("expression")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Expression { get; init; }
}
