using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Represents the <c>textDocument/onTypeFormatting</c> capability that the server advertises.</summary>
internal readonly record struct DocumentOnTypeFormattingProviderCapability
{
	/// <summary>The first character that triggers formatting when typed, such as <c>}</c>.</summary>
	[JsonPropertyName("firstTriggerCharacter")]
	public string? FirstTriggerCharacter { get; init; }

	/// <summary>
	/// The further characters that trigger formatting when typed, or <see langword="null"/> when the server named none.
	/// </summary>
	/// <remarks>
	/// A malformed entry is skipped, so one bad character does not fail the handshake.
	/// </remarks>
	[JsonPropertyName("moreTriggerCharacter")]
	[JsonConverter(typeof(TolerantListJsonConverter<string>))]
	public IReadOnlyList<string>? MoreTriggerCharacter { get; init; }
}
