using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Converts the LSP text-document sync capability from either numeric or object form.</summary>
/// <remarks>
/// Reading keeps the <c>change</c> kind, the <c>openClose</c> flag and the <c>save</c> option; the other members
/// of the object form (<c>willSave</c>, <c>willSaveWaitUntil</c>) are not retained. An unrecognized numeric kind (or a missing <c>change</c> member)
/// maps to <see cref="TextDocumentSyncKind.None"/>, and so does a value of any other shape, which also reads as asking for neither the open
/// nor the close. Writing emits the kind as its numeric form when the number says everything the capability states, and as an object with the kind,
/// the open and close flag and the save option otherwise.
/// </remarks>
internal sealed class TextDocumentSyncCapabilityJsonConverter : JsonConverter<TextDocumentSyncCapability>
{
	private readonly record struct TextDocumentSyncCapabilityObject(
		[property: JsonPropertyName("change")] JsonElement Change,
		[property: JsonPropertyName("openClose")] JsonElement OpenClose,
		[property: JsonPropertyName("save")] JsonElement Save
	);

	/// <inheritdoc/>
	public override TextDocumentSyncCapability Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		switch (reader.TokenType)
		{
			case JsonTokenType.Number:
				return reader.TryGetInt32(out int rawSyncKind) ? ReadNumber(rawSyncKind) : NoSynchronization;

			case JsonTokenType.StartObject:
				return ReadObject(ref reader, options);

			case JsonTokenType.Null:
				return NoSynchronization;

			default:
				using (var ignored = JsonDocument.ParseValue(ref reader))
				{ }

				return NoSynchronization;
		}
	}

	// The specification's default is None, which asks for neither the open nor the close.
	private static TextDocumentSyncCapability NoSynchronization => new(TextDocumentSyncKind.None) { OpenClose = false };

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, TextDocumentSyncCapability value, JsonSerializerOptions options)
	{
		// The number form already says that a kind other than None asks for open and close and that None asks for neither.
		bool numberFormSaysIt = value.OpenClose is null || value.OpenClose == (value.Kind != TextDocumentSyncKind.None);

		if (value.Save is null && numberFormSaysIt)
		{
			writer.WriteNumberValue((int)value.Kind);
			return;
		}

		writer.WriteStartObject();
		writer.WriteNumber("change", (int)value.Kind);

		if (value.OpenClose is { } openClose)
			writer.WriteBoolean("openClose", openClose);

		if (value.Save is { } save)
		{
			writer.WritePropertyName("save");
			JsonSerializer.Serialize(writer, save, options);
		}

		writer.WriteEndObject();
	}

	// The number form is a synchronization kind: it implies open and close for a kind that synchronizes documents, and none for a kind that does not.
	private static TextDocumentSyncCapability ReadNumber(int rawSyncKind)
	{
		return rawSyncKind switch
		{
			0 => new(TextDocumentSyncKind.None) { OpenClose = false },
			1 => new(TextDocumentSyncKind.Full) { OpenClose = true },
			2 => new(TextDocumentSyncKind.Incremental) { OpenClose = true },
			_ => NoSynchronization,
		};
	}

	private static TextDocumentSyncCapability ReadObject(ref Utf8JsonReader reader, JsonSerializerOptions options)
	{
		TextDocumentSyncCapabilityObject payload = JsonSerializer.Deserialize<TextDocumentSyncCapabilityObject>(ref reader, options);

		TextDocumentSyncKind kind =
			payload.Change.ValueKind == JsonValueKind.Number && payload.Change.TryGetInt32(out int rawSyncKind)
				? ParseTextDocumentSyncKind(rawSyncKind)
				: TextDocumentSyncKind.None;

		// The specification sends no open and close when the member is omitted, so only a boolean true asks for them.
		return new(kind) { OpenClose = payload.OpenClose.ValueKind == JsonValueKind.True, Save = ParseSave(payload.Save) };
	}

	// The wire form is a boolean or an options object; a server that asks for no save, or writes any other shape, asks for no notification.
	private static SaveOptionsPayload? ParseSave(JsonElement save)
	{
		return save.ValueKind switch
		{
			JsonValueKind.True => (SaveOptionsPayload?)new SaveOptionsPayload(),

			JsonValueKind.Object => (SaveOptionsPayload?)
				new SaveOptionsPayload
				{
					IncludeText = save.TryGetProperty("includeText", out JsonElement includeText) && includeText.ValueKind == JsonValueKind.True,
				},

			_ => null,
		};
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
