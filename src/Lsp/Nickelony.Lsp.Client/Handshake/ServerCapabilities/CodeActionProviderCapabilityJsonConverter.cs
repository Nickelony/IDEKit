using System.Text.Json;
using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Converts the <c>codeActionProvider</c> capability.</summary>
/// <remarks>
/// Reading accepts a boolean or an options object;
/// writing emits the options object when the server advertised <c>resolveProvider</c> or <c>codeActionKinds</c>,
/// and the boolean form otherwise. A non-boolean <c>resolveProvider</c> counts as not advertised,
/// a non-array <c>codeActionKinds</c> reads as none, and an entry of it that is not a string is skipped.
/// </remarks>
internal sealed class CodeActionProviderCapabilityJsonConverter : JsonConverter<CodeActionProviderCapability>
{
	/// <inheritdoc/>
	public override CodeActionProviderCapability Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		switch (reader.TokenType)
		{
			case JsonTokenType.True:
				return new(IsSupported: true, ResolveProvider: null);

			case JsonTokenType.False:
				return new(IsSupported: false, ResolveProvider: null);

			case JsonTokenType.StartObject:
				return ReadObject(ref reader);

			case JsonTokenType.Null:
				return default;

			default:
				reader.Skip();
				return new(IsSupported: false, ResolveProvider: null);
		}
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, CodeActionProviderCapability value, JsonSerializerOptions options)
	{
		if (!value.IsSupported || (value.ResolveProvider is null && value.CodeActionKinds is null))
		{
			writer.WriteBooleanValue(value.IsSupported);
			return;
		}

		writer.WriteStartObject();

		if (value.CodeActionKinds is { } kinds)
		{
			writer.WriteStartArray("codeActionKinds");

			foreach (string kind in kinds)
				writer.WriteStringValue(kind);

			writer.WriteEndArray();
		}

		if (value.ResolveProvider is { } resolveProvider)
			writer.WriteBoolean("resolveProvider", resolveProvider);

		writer.WriteEndObject();
	}

	private static CodeActionProviderCapability ReadObject(ref Utf8JsonReader reader)
	{
		using var document = JsonDocument.ParseValue(ref reader);

		return new(IsSupported: true, JsonElementReader.GetBoolean(document.RootElement, "resolveProvider"))
		{
			CodeActionKinds = ReadKinds(document.RootElement),
		};
	}

	private static List<string>? ReadKinds(JsonElement options)
	{
		if (
			!JsonElementReader.TryGetProperty(options, "codeActionKinds", out JsonElement kindsElement)
			|| kindsElement.ValueKind != JsonValueKind.Array
		)
		{
			return null;
		}

		List<string> kinds = [];

		foreach (JsonElement kind in kindsElement.EnumerateArray())
		{
			if (kind.ValueKind == JsonValueKind.String && kind.GetString() is { } text)
				kinds.Add(text);
		}

		return kinds;
	}
}
