using System.Text.Json;
using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Converts the <c>renameProvider</c> capability.</summary>
/// <remarks>
/// Reading accepts a boolean or an options object; writing emits the options object when the server advertised
/// the <c>prepareProvider</c> flag, and the boolean form otherwise. A non-boolean <c>prepareProvider</c> counts
/// as not advertised.
/// </remarks>
internal sealed class RenameProviderCapabilityJsonConverter : JsonConverter<RenameProviderCapability>
{
	/// <inheritdoc/>
	public override RenameProviderCapability Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		switch (reader.TokenType)
		{
			case JsonTokenType.True:
				return new(IsSupported: true, PrepareProvider: null);

			case JsonTokenType.False:
				return new(IsSupported: false, PrepareProvider: null);

			case JsonTokenType.StartObject:
				return ReadObject(ref reader);

			case JsonTokenType.Null:
				return default;

			default:
				reader.Skip();
				return new(IsSupported: false, PrepareProvider: null);
		}
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, RenameProviderCapability value, JsonSerializerOptions options)
	{
		if (value is { IsSupported: true, PrepareProvider: { } prepareProvider })
		{
			writer.WriteStartObject();
			writer.WriteBoolean("prepareProvider", prepareProvider);
			writer.WriteEndObject();
		}
		else
		{
			writer.WriteBooleanValue(value.IsSupported);
		}
	}

	private static RenameProviderCapability ReadObject(ref Utf8JsonReader reader)
	{
		using var document = JsonDocument.ParseValue(ref reader);

		bool? prepareProvider = JsonElementReader.TryGetProperty(document.RootElement, "prepareProvider", out JsonElement prepareProviderElement)
			? prepareProviderElement.ValueKind switch
			{
				JsonValueKind.True => true,
				JsonValueKind.False => false,
				_ => null,
			}
			: null;

		return new(IsSupported: true, prepareProvider);
	}
}
