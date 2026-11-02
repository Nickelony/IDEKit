using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Converts the LSP text-document sync capability from either numeric or object form.</summary>
/// <remarks>
/// Reading keeps the <c>change</c> kind and the <c>save</c> option; the other members of the object form (<c>openClose</c>, <c>willSave</c>,
/// <c>willSaveWaitUntil</c>) are not retained. An unrecognized numeric kind (or a missing <c>change</c> member) maps to
/// <see cref="TextDocumentSyncKind.None"/>. Writing emits the kind as its numeric form, or as an object with the kind and the save option when the
/// capability asks for saves.
/// </remarks>
internal sealed class TextDocumentSyncCapabilityJsonConverter : JsonConverter<TextDocumentSyncCapability>
{
	private readonly record struct TextDocumentSyncCapabilityObject(
		[property: JsonPropertyName("change")] JsonElement Change,
		[property: JsonPropertyName("save")] JsonElement Save
	);

	/// <inheritdoc/>
	public override TextDocumentSyncCapability Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		switch (reader.TokenType)
		{
			case JsonTokenType.Number:
				return reader.TryGetInt32(out int rawSyncKind)
					? new TextDocumentSyncCapability(ParseTextDocumentSyncKind(rawSyncKind))
					: new TextDocumentSyncCapability(TextDocumentSyncKind.None);

			case JsonTokenType.StartObject:
				return ReadObject(ref reader, options);

			case JsonTokenType.Null:
				return default;

			default:
				using (var ignored = JsonDocument.ParseValue(ref reader))
				{ }

				return new(TextDocumentSyncKind.None);
		}
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, TextDocumentSyncCapability value, JsonSerializerOptions options)
	{
		if (value.Save is not { } save)
		{
			writer.WriteNumberValue((int)value.Kind);
			return;
		}

		writer.WriteStartObject();
		writer.WriteNumber("change", (int)value.Kind);
		writer.WritePropertyName("save");
		JsonSerializer.Serialize(writer, save, options);
		writer.WriteEndObject();
	}

	private static TextDocumentSyncCapability ReadObject(ref Utf8JsonReader reader, JsonSerializerOptions options)
	{
		TextDocumentSyncCapabilityObject payload = JsonSerializer.Deserialize<TextDocumentSyncCapabilityObject>(ref reader, options);

		TextDocumentSyncKind kind =
			payload.Change.ValueKind == JsonValueKind.Number && payload.Change.TryGetInt32(out int rawSyncKind)
				? ParseTextDocumentSyncKind(rawSyncKind)
				: TextDocumentSyncKind.None;

		return new(kind) { Save = ParseSave(payload.Save) };
	}

	// The wire form is a boolean or an options object; a server that asks for no save, or writes any other shape, asks for no notification.
	private static SaveOptionsPayload? ParseSave(JsonElement save)
	{
		switch (save.ValueKind)
		{
			case JsonValueKind.True:
				return new SaveOptionsPayload();

			case JsonValueKind.Object:
				return new SaveOptionsPayload
				{
					IncludeText = save.TryGetProperty("includeText", out JsonElement includeText) && includeText.ValueKind == JsonValueKind.True,
				};

			default:
				return null;
		}
	}

	private static TextDocumentSyncKind ParseTextDocumentSyncKind(int rawSyncKind)
	{
		return rawSyncKind switch
		{
			0 => TextDocumentSyncKind.None,
			1 => TextDocumentSyncKind.Full,
			2 => TextDocumentSyncKind.Incremental,
			_ => TextDocumentSyncKind.None,
		};
	}
}
