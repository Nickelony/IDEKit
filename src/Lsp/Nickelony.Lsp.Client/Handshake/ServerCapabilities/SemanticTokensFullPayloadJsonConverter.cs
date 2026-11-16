using System.Text.Json;
using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Converts the semantic tokens full capability, whose wire shape is a boolean or an object carrying an optional
/// <c>delta</c> flag.
/// </summary>
/// <remarks>
/// The object form signals that full requests are supported, and its <c>delta</c> flag whether the server
/// also answers delta requests. Any non-boolean, non-object JSON kind counts as not supported.
/// </remarks>
internal sealed class SemanticTokensFullPayloadJsonConverter : JsonConverter<SemanticTokensFullPayload>
{
	/// <inheritdoc/>
	public override SemanticTokensFullPayload Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		return reader.TokenType switch
		{
			JsonTokenType.True => new SemanticTokensFullPayload(true),
			JsonTokenType.False => new SemanticTokensFullPayload(false),
			JsonTokenType.StartObject => ReadObject(ref reader),
			JsonTokenType.Null => default,
			_ => ReadUnsupported(ref reader),
		};
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, SemanticTokensFullPayload value, JsonSerializerOptions options) =>
		writer.WriteBooleanValue(value.IsSupported);

	private static SemanticTokensFullPayload ReadObject(ref Utf8JsonReader reader)
	{
		// The object form carries only an optional `delta` flag; its presence means full requests are supported.
		using var document = JsonDocument.ParseValue(ref reader);
		return new SemanticTokensFullPayload(true) { Delta = JsonElementReader.GetBoolean(document.RootElement, "delta") == true };
	}

	private static SemanticTokensFullPayload ReadUnsupported(ref Utf8JsonReader reader)
	{
		reader.Skip();
		return new SemanticTokensFullPayload(false);
	}
}
