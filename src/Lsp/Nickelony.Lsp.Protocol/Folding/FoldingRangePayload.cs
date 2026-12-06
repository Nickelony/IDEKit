using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents one folding range returned by a language server.</summary>
/// <remarks>
/// The line members stay nullable although LSP marks them required, so a range that lacks one is skipped
/// with a warning instead of failing the whole response. A character member is <see langword="null"/> when the server
/// left it out; the protocol then means the end of the line, and a client that advertises <c>lineFoldingOnly</c>
/// ignores both character members.
/// </remarks>
public sealed record FoldingRangePayload
{
	/// <summary>The zero-based line on which the folded range starts.</summary>
	[JsonPropertyName("startLine")]
	public int? StartLine { get; init; }

	/// <summary>The zero-based character on the start line where the range starts.</summary>
	[JsonPropertyName("startCharacter")]
	public int? StartCharacter { get; init; }

	/// <summary>
	/// The zero-based line on which the folded range ends; the folded area includes its last character.
	/// </summary>
	[JsonPropertyName("endLine")]
	public int? EndLine { get; init; }

	/// <summary>The zero-based character on the end line where the range ends.</summary>
	[JsonPropertyName("endCharacter")]
	public int? EndCharacter { get; init; }

	/// <summary>
	/// The kind of the range, such as <c>comment</c>, <c>imports</c> or <c>region</c>,
	/// or <see langword="null"/> when the server named none; a server may send any other string.
	/// </summary>
	[JsonPropertyName("kind")]
	public string? Kind { get; init; }

	/// <summary>
	/// The text that stands in for the folded range, when the client advertised <c>collapsedText</c> support.
	/// </summary>
	[JsonPropertyName("collapsedText")]
	public string? CollapsedText { get; init; }
}
