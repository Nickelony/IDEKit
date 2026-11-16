using System.Text.Json;
using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Converts the <c>signatureHelpProvider</c> capability, which may be advertised as either a boolean
/// or an options object.
/// </summary>
/// <remarks>
/// Reading accepts a boolean or an options object; writing emits the options object when the server named a character,
/// and the boolean form otherwise. A character list that is not an array of strings counts as empty, and an entry
/// that is not a string is skipped.
/// </remarks>
internal sealed class SignatureHelpProviderCapabilityJsonConverter : JsonConverter<SignatureHelpProviderCapability>
{
	/// <inheritdoc/>
	public override SignatureHelpProviderCapability Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		return reader.TokenType switch
		{
			JsonTokenType.True => new SignatureHelpProviderCapability(true, [], []),
			JsonTokenType.StartObject => ReadObject(ref reader),
			JsonTokenType.False or JsonTokenType.Null => new SignatureHelpProviderCapability(false, [], []),
			_ => ReadUnsupported(ref reader),
		};
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, SignatureHelpProviderCapability value, JsonSerializerOptions options)
	{
		if (!value.IsSupported || (value.TriggerCharacters.Count == 0 && value.RetriggerCharacters.Count == 0))
		{
			writer.WriteBooleanValue(value.IsSupported);
			return;
		}

		writer.WriteStartObject();

		WriteCharacters(writer, "triggerCharacters", value.TriggerCharacters);
		WriteCharacters(writer, "retriggerCharacters", value.RetriggerCharacters);

		writer.WriteEndObject();
	}

	private static void WriteCharacters(Utf8JsonWriter writer, string propertyName, IReadOnlyList<string> characters)
	{
		if (characters.Count == 0)
			return;

		writer.WriteStartArray(propertyName);

		foreach (string character in characters)
			writer.WriteStringValue(character);

		writer.WriteEndArray();
	}

	private static SignatureHelpProviderCapability ReadObject(ref Utf8JsonReader reader)
	{
		using var document = JsonDocument.ParseValue(ref reader);

		return new SignatureHelpProviderCapability(
			true,
			ReadCharacters(document.RootElement, "triggerCharacters"),
			ReadCharacters(document.RootElement, "retriggerCharacters")
		);
	}

	private static IReadOnlyList<string> ReadCharacters(JsonElement options, string propertyName)
	{
		if (!JsonElementReader.TryGetProperty(options, propertyName, out JsonElement list) || list.ValueKind != JsonValueKind.Array)
			return [];

		return [.. list.EnumerateArray().Where(entry => entry.ValueKind == JsonValueKind.String).Select(entry => entry.GetString()).OfType<string>()];
	}

	private static SignatureHelpProviderCapability ReadUnsupported(ref Utf8JsonReader reader)
	{
		reader.Skip();
		return new SignatureHelpProviderCapability(false, [], []);
	}
}
