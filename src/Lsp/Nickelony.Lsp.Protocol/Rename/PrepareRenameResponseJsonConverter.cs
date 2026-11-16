using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Reads and writes the three shapes of a <c>textDocument/prepareRename</c> result.</summary>
internal sealed class PrepareRenameResponseJsonConverter : JsonConverter<PrepareRenameResponse>
{
	/// <inheritdoc/>
	public override PrepareRenameResponse Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		using var document = JsonDocument.ParseValue(ref reader);
		JsonElement root = document.RootElement;

		if (root.ValueKind != JsonValueKind.Object)
			return new PrepareRenameResponse();

		if (JsonElementReader.TryGetProperty(root, "range", out _))
		{
			RangePayload? range = RangePayloadJsonConverter.ReadRangeProperty(
				payloadElement: root,
				propertyName: "range",
				allowNegative: false,
				allowInverted: false
			);

			string? placeholder =
				JsonElementReader.TryGetProperty(root, "placeholder", out JsonElement placeholderElement)
				&& placeholderElement.ValueKind == JsonValueKind.String
					? placeholderElement.GetString()
					: null;

			return new PrepareRenameResponse { Range = range, Placeholder = placeholder };
		}

		if (
			RangePayloadJsonConverter.TryReadPosition(
				element: root,
				propertyName: "start",
				position: out PositionPayload start,
				requireNonNegativeCoordinates: true
			)
			&& RangePayloadJsonConverter.TryReadPosition(
				element: root,
				propertyName: "end",
				position: out PositionPayload end,
				requireNonNegativeCoordinates: true
			)
		)
		{
			var bare = new RangePayload(start, end);
			return bare.IsReversed ? new PrepareRenameResponse() : new PrepareRenameResponse { Range = bare };
		}

		bool defaultBehavior =
			JsonElementReader.TryGetProperty(root, "defaultBehavior", out JsonElement defaultBehaviorElement)
			&& defaultBehaviorElement.ValueKind == JsonValueKind.True;

		return new PrepareRenameResponse { DefaultBehavior = defaultBehavior };
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, PrepareRenameResponse value, JsonSerializerOptions options)
	{
		if (value.Range is { } range && value.Placeholder is null)
		{
			RangePayloadJsonConverter.WriteRange(writer, range);
			return;
		}

		writer.WriteStartObject();

		if (value.Range is { } rangeWithPlaceholder)
		{
			writer.WritePropertyName("range");
			RangePayloadJsonConverter.WriteRange(writer, rangeWithPlaceholder);
		}

		if (value.Placeholder is { } placeholder)
			writer.WriteString("placeholder", placeholder);

		if (value.DefaultBehavior)
			writer.WriteBoolean("defaultBehavior", true);

		writer.WriteEndObject();
	}
}
