using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Converts the <c>insertText</c> of an inline completion item between its string form and its <c>StringValue</c> form.
/// </summary>
internal sealed class InlineCompletionInsertTextJsonConverter : JsonConverter<InlineCompletionInsertTextPayload>
{
	private const string SnippetKind = "snippet";

	/// <inheritdoc/>
	public override InlineCompletionInsertTextPayload? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		switch (reader.TokenType)
		{
			case JsonTokenType.String:
				return new InlineCompletionInsertTextPayload(reader.GetString() ?? string.Empty, IsSnippet: false);

			case JsonTokenType.StartObject:
				using (var document = JsonDocument.ParseValue(ref reader))
				{
					JsonElement root = document.RootElement;

					if (!root.TryGetProperty("value", out JsonElement value) || value.ValueKind != JsonValueKind.String)
						return null;

					bool isSnippet =
						root.TryGetProperty("kind", out JsonElement kind)
						&& kind.ValueKind == JsonValueKind.String
						&& kind.GetString() == SnippetKind;

					return new InlineCompletionInsertTextPayload(value.GetString() ?? string.Empty, isSnippet);
				}

			default:
				reader.Skip();
				return null;
		}
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, InlineCompletionInsertTextPayload value, JsonSerializerOptions options)
	{
		if (!value.IsSnippet)
		{
			writer.WriteStringValue(value.Value);
			return;
		}

		writer.WriteStartObject();

		writer.WriteString("kind", SnippetKind);
		writer.WriteString("value", value.Value);

		writer.WriteEndObject();
	}
}
