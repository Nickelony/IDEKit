using System.Text.Json;
using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Converts the LSP text-document sync capability from either numeric or object form.</summary>
/// <remarks>
/// <para>
/// Reading keeps the <c>change</c> kind, the <c>openClose</c> flag, the <c>save</c> option and the <c>willSave</c>
/// and <c>willSaveWaitUntil</c> flags of the object form. A missing <c>change</c> member or an unrecognized numeric
/// kind reads as <see cref="TextDocumentSyncKind.None"/>, and so does a value of any other shape, which also reads
/// as asking for neither the open nor the close.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// The number form of a kind that synchronizes documents asks for the open and the close, and for the save
/// without the text, as vscode-languageclient reads it. The number form of <see cref="TextDocumentSyncKind.None"/> asks
/// for neither.
/// </description>
/// </item>
/// <item>
/// <description>
/// Writing emits the kind as its number when the number says everything the capability states, and as an object
/// with the kind, the open and close flag and the save option otherwise.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class TextDocumentSyncCapabilityJsonConverter : JsonConverter<TextDocumentSyncCapability>
{
	private readonly record struct TextDocumentSyncCapabilityObject(
		[property: JsonPropertyName("change")] JsonElement Change,
		[property: JsonPropertyName("openClose")] JsonElement OpenClose,
		[property: JsonPropertyName("save")] JsonElement Save,
		[property: JsonPropertyName("willSave")] JsonElement WillSave,
		[property: JsonPropertyName("willSaveWaitUntil")] JsonElement WillSaveWaitUntil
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
				reader.Skip();
				return NoSynchronization;
		}
	}

	// The specification's default is None, which asks for neither the open nor the close.
	private static TextDocumentSyncCapability NoSynchronization => new(TextDocumentSyncKind.None) { OpenClose = false };

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, TextDocumentSyncCapability value, JsonSerializerOptions options)
	{
		// The number form already says that a kind other than None asks for open and close and for the save without the text, and that None asks
		// for none of them.
		bool numberFormSaysIt =
			(value.OpenClose is null || value.OpenClose == (value.Kind != TextDocumentSyncKind.None))
			&& value.Save == NumberFormSave(value.Kind)
			&& !value.WillSave
			&& !value.WillSaveWaitUntil;

		if (numberFormSaysIt)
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

		if (value.WillSave)
			writer.WriteBoolean("willSave", true);

		if (value.WillSaveWaitUntil)
			writer.WriteBoolean("willSaveWaitUntil", true);

		writer.WriteEndObject();
	}

	// The number form is a synchronization kind: it implies open and close and a save without the text for a kind that synchronizes documents,
	// and none of them for a kind that does not.
	private static TextDocumentSyncCapability ReadNumber(int rawSyncKind)
	{
		return rawSyncKind switch
		{
			0 => new(TextDocumentSyncKind.None) { OpenClose = false },
			1 => new(TextDocumentSyncKind.Full) { OpenClose = true, Save = NumberFormSave(TextDocumentSyncKind.Full) },
			2 => new(TextDocumentSyncKind.Incremental) { OpenClose = true, Save = NumberFormSave(TextDocumentSyncKind.Incremental) },
			_ => NoSynchronization,
		};
	}

	private static SaveOptionsPayload? NumberFormSave(TextDocumentSyncKind kind) =>
		kind == TextDocumentSyncKind.None ? null : new SaveOptionsPayload();

	private static TextDocumentSyncCapability ReadObject(ref Utf8JsonReader reader, JsonSerializerOptions options)
	{
		TextDocumentSyncCapabilityObject payload = JsonSerializer.Deserialize<TextDocumentSyncCapabilityObject>(ref reader, options);

		TextDocumentSyncKind kind =
			payload.Change.ValueKind == JsonValueKind.Number && payload.Change.TryGetInt32(out int rawSyncKind)
				? ParseTextDocumentSyncKind(rawSyncKind)
				: TextDocumentSyncKind.None;

		// The specification sends no open and close when the member is omitted, so only a boolean true asks for them.
		return new(kind)
		{
			OpenClose = payload.OpenClose.ValueKind == JsonValueKind.True,
			Save = ParseSave(payload.Save),
			WillSave = payload.WillSave.ValueKind == JsonValueKind.True,
			WillSaveWaitUntil = payload.WillSaveWaitUntil.ValueKind == JsonValueKind.True,
		};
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
