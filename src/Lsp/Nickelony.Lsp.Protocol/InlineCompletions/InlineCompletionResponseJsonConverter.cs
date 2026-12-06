using System.Text.Json;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Accepts inline completion responses in either LSP wire form when reading and writes the list form.
/// </summary>
internal sealed class InlineCompletionResponseJsonConverter : TolerantPayloadJsonConverter<InlineCompletionResponse>
{
	public InlineCompletionResponseJsonConverter() { }

	/// <param name="logger">The logger used for malformed-payload diagnostics.</param>
	public InlineCompletionResponseJsonConverter(ILogger? logger)
		: base(logger) { }

	/// <inheritdoc/>
	public override InlineCompletionResponse? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		using var document = JsonDocument.ParseValue(ref reader);

		JsonElement root = document.RootElement;
		JsonElement itemsElement = root;

		if (root.ValueKind == JsonValueKind.Object && !JsonElementReader.TryGetProperty(root, "items", out itemsElement))
		{
			Logger.LogWarning("Ignoring a malformed inline completion list because its 'items' property was missing.");
			return new InlineCompletionResponse([]);
		}

		if (itemsElement.ValueKind != JsonValueKind.Array)
		{
			Logger.LogWarning("Ignoring a malformed inline completion response because its items had JSON kind {Kind}.", itemsElement.ValueKind);
			return new InlineCompletionResponse([]);
		}

		var items = new List<InlineCompletionItemPayload>(itemsElement.GetArrayLength());

		foreach (JsonElement itemElement in itemsElement.EnumerateArray())
		{
			if (itemElement.ValueKind != JsonValueKind.Object)
			{
				// A JSON null entry is skipped without a warning, as in the other lists.
				if (itemElement.ValueKind != JsonValueKind.Null)
					Logger.LogWarning("Skipping malformed inline completion item because its JSON kind {Kind} is not an object.", itemElement.ValueKind);

				continue;
			}

			if (TryReadElement(element: itemElement, options, elementDescription: "inline completion item", value: out InlineCompletionItemPayload? item))
				items.Add(item);
		}

		return new InlineCompletionResponse(items);
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, InlineCompletionResponse value, JsonSerializerOptions options)
	{
		writer.WriteStartObject();
		writer.WritePropertyName("items");
		JsonSerializer.Serialize(writer, value.Items, options);
		writer.WriteEndObject();
	}
}
