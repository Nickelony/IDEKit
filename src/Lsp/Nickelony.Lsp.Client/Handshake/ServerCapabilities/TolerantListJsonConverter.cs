using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Client;

/// <summary>Reads a list of a server capability and skips each element that does not bind.</summary>
/// <typeparam name="TElement">The element type of the list.</typeparam>
/// <remarks>
/// One malformed entry does not fail the handshake, and a root that is not an array reads as an empty list.
/// </remarks>
internal sealed class TolerantListJsonConverter<TElement> : JsonConverter<IReadOnlyList<TElement>>
{
	/// <inheritdoc/>
	public override IReadOnlyList<TElement>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		using var document = JsonDocument.ParseValue(ref reader);

		if (document.RootElement.ValueKind != JsonValueKind.Array)
			return [];

		var elements = new List<TElement>(document.RootElement.GetArrayLength());

		foreach (JsonElement element in document.RootElement.EnumerateArray())
		{
			try
			{
				if (element.Deserialize<TElement>(options) is { } bound)
					elements.Add(bound);
			}
			catch (JsonException)
			{
				// The entry is malformed, and the entries after it still bind.
			}
		}

		return elements;
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, IReadOnlyList<TElement> value, JsonSerializerOptions options)
	{
		writer.WriteStartArray();

		foreach (TElement element in value)
			JsonSerializer.Serialize(writer, element, options);

		writer.WriteEndArray();
	}
}
