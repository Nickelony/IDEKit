using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Converts the label of an inlay hint between its string form and its list-of-parts form.</summary>
internal sealed class InlayHintLabelPayloadJsonConverter : JsonConverter<InlayHintLabelPayload>
{
	/// <inheritdoc/>
	public override InlayHintLabelPayload? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		switch (reader.TokenType)
		{
			case JsonTokenType.String:
				return new InlayHintLabelPayload([new InlayHintLabelPartPayload { Value = reader.GetString() }]);

			case JsonTokenType.StartArray:
				var parts = new List<InlayHintLabelPartPayload>();

				while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
				{
					if (JsonSerializer.Deserialize<InlayHintLabelPartPayload>(ref reader, options) is { } part)
						parts.Add(part);
				}

				return new InlayHintLabelPayload(parts);

			default:
				reader.Skip();
				return null;
		}
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, InlayHintLabelPayload value, JsonSerializerOptions options)
	{
		if (value.Parts is [{ Tooltip: null, Location: null, Command: null, Value: { } text }])
		{
			writer.WriteStringValue(text);
			return;
		}

		JsonSerializer.Serialize(writer, value.Parts, options);
	}
}
