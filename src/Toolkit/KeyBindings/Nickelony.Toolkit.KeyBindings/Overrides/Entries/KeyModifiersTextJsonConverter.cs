using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Toolkit.KeyBindings.OverrideEntries;

/// <summary>Reads the <c>modifiers</c> of a persisted stroke as text, from a string or from a version 4 number.</summary>
/// <remarks>
/// A string reads as written. A whole number, which a document of the version before the names stores, reads as its
/// decimal text, so the stroke holds what the XML form holds and the codec reads one shape. Any other JSON kind is a
/// <see cref="JsonException"/>. Writing emits the text as a string.
/// </remarks>
internal sealed class KeyModifiersTextJsonConverter : JsonConverter<string>
{
	/// <inheritdoc/>
	public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		switch (reader.TokenType)
		{
			case JsonTokenType.String:
				return reader.GetString() ?? string.Empty;

			case JsonTokenType.Number when reader.TryGetInt32(out int number):
				return number.ToString(CultureInfo.InvariantCulture);

			default:
				throw new JsonException($"The modifiers of a stroke must be a string or a whole number, and this is {reader.TokenType}.");
		}
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}
