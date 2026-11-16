using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Accepts completion responses in either LSP wire form when reading and serializes the typed response using
/// the completion-list form.
/// </summary>
/// <remarks>
/// Accepts an item array or a completion list; malformed elements are skipped with a warning.
/// Writing emits the completion-list shape.
/// </remarks>
internal sealed class CompletionResponseJsonConverter : TolerantPayloadJsonConverter<CompletionResponse>
{
	public CompletionResponseJsonConverter() { }

	/// <param name="logger">The logger used for malformed-payload diagnostics.</param>
	public CompletionResponseJsonConverter(ILogger? logger)
		: base(logger) { }

	/// <inheritdoc/>
	public override CompletionResponse? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		using var document = JsonDocument.ParseValue(ref reader);

		JsonElement root = document.RootElement;

		IReadOnlyList<CompletionItemPayload>? items = null;
		bool isIncomplete = false;

		if (root.ValueKind == JsonValueKind.Array)
		{
			items = DeserializeItems(root, itemDefaultsElement: null, options);
		}
		else if (root.ValueKind == JsonValueKind.Object)
		{
			bool hasSupportedItemsShape = false;

			if (JsonElementReader.TryGetProperty(root, "items", out JsonElement itemsElement))
			{
				if (itemsElement.ValueKind == JsonValueKind.Array)
				{
					JsonElement? itemDefaultsElement =
						JsonElementReader.TryGetProperty(root, "itemDefaults", out JsonElement defaultsElement)
						&& defaultsElement.ValueKind == JsonValueKind.Object
							? defaultsElement
							: null;

					items = DeserializeItems(itemsElement, itemDefaultsElement, options);

					hasSupportedItemsShape = true;
				}
				else if (itemsElement.ValueKind == JsonValueKind.Null)
				{
					items = null;
					hasSupportedItemsShape = true;
				}
				else
				{
					Logger.LogWarning(
						"Ignoring malformed completion-list payload because 'items' had unsupported JSON kind {Kind}.",
						itemsElement.ValueKind
					);
				}
			}
			else
			{
				Logger.LogWarning("Ignoring malformed completion-list payload because the 'items' property was missing.");
			}

			if (
				hasSupportedItemsShape
				&& JsonElementReader.TryGetProperty(root, "isIncomplete", out JsonElement isIncompleteElement)
				&& (isIncompleteElement.ValueKind == JsonValueKind.True || isIncompleteElement.ValueKind == JsonValueKind.False)
			)
			{
				isIncomplete = isIncompleteElement.GetBoolean();
			}
		}
		else
		{
			Logger.LogWarning(
				"Ignoring malformed completion response because its JSON kind {Kind} is neither an array nor an object.",
				root.ValueKind
			);
		}

		return new(items, isIncomplete);
	}

	private List<CompletionItemPayload> DeserializeItems(JsonElement itemsElement, JsonElement? itemDefaultsElement, JsonSerializerOptions options)
	{
		var items = new List<CompletionItemPayload>(itemsElement.GetArrayLength());

		CompletionItemDefaultsApplier? defaults = itemDefaultsElement is JsonElement defaultsElement
			? new CompletionItemDefaultsApplier(defaultsElement, options)
			: null;

		foreach (JsonElement itemElement in itemsElement.EnumerateArray())
		{
			if (itemElement.ValueKind != JsonValueKind.Object)
			{
				// Spec-shaped items are objects; one malformed element must not fail the whole list.
				if (itemElement.ValueKind != JsonValueKind.Null)
					Logger.LogWarning("Skipping malformed completion item because its JSON kind {Kind} is not an object.", itemElement.ValueKind);

				continue;
			}

			// An item whose members do not bind (for example an illegal text-edit union or a partial position)
			// is dropped with a warning; the rest of the list stays usable. The item is bound once and the list
			// defaults are folded into the bound payload afterwards, so the item is not parsed a second time.
			if (!TryReadElement(element: itemElement, options, elementDescription: "completion item", value: out CompletionItemPayload? item))
				continue;

			items.Add(defaults is null ? item : defaults.Apply(item, itemElement));
		}

		return items;
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, CompletionResponse value, JsonSerializerOptions options)
	{
		writer.WriteStartObject();
		writer.WriteBoolean("isIncomplete", value.IsIncomplete);
		writer.WritePropertyName("items");

		if (value.Items is null)
			writer.WriteNullValue();
		else
			JsonSerializer.Serialize(writer, value.Items, options);

		writer.WriteEndObject();
	}
}
