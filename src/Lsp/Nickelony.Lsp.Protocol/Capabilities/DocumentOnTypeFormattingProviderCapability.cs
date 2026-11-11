using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the <c>textDocument/onTypeFormatting</c> capability that the server advertises.</summary>
public readonly record struct DocumentOnTypeFormattingProviderCapability
{
	/// <summary>The first character that triggers formatting when typed, such as <c>}</c>.</summary>
	[JsonPropertyName("firstTriggerCharacter")]
	public string? FirstTriggerCharacter { get; init; }

	/// <summary>The further characters that trigger formatting when typed, or <see langword="null"/> when the server named none.</summary>
	/// <remarks>
	/// A malformed entry is skipped, so one bad character does not fail the handshake.
	/// </remarks>
	[JsonPropertyName("moreTriggerCharacter")]
	[JsonConverter(typeof(TolerantCollectionJsonConverter<string>))]
	public IReadOnlyList<string>? MoreTriggerCharacter { get; init; }
}
