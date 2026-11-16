using System.Text.Json;
using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Converts a provider capability that the server may advertise as either a boolean or an options object
/// with a <c>resolveProvider</c> flag.
/// </summary>
/// <typeparam name="TCapability">The capability value the converter reads and writes.</typeparam>
/// <remarks>
/// Reading accepts a boolean or an options object; writing always emits the boolean form.
/// A non-boolean <c>resolveProvider</c> counts as not advertised.
/// </remarks>
internal abstract class ResolvableProviderCapabilityJsonConverter<TCapability> : JsonConverter<TCapability>
	where TCapability : struct
{
	/// <inheritdoc/>
	public sealed override TCapability Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		return reader.TokenType switch
		{
			JsonTokenType.True => Create(isSupported: true, resolveProvider: null),
			JsonTokenType.False => Create(isSupported: false, resolveProvider: null),
			JsonTokenType.StartObject => ReadObject(ref reader),
			JsonTokenType.Null => default,
			_ => ReadUnsupported(ref reader),
		};
	}

	/// <inheritdoc/>
	public sealed override void Write(Utf8JsonWriter writer, TCapability value, JsonSerializerOptions options) =>
		writer.WriteBooleanValue(IsSupported(value));

	/// <summary>Creates the capability value.</summary>
	/// <param name="isSupported">Whether the server supports the feature.</param>
	/// <param name="resolveProvider">
	/// Whether the server supports resolving, or <see langword="null"/> when it did not advertise the flag.
	/// </param>
	protected abstract TCapability Create(bool isSupported, bool? resolveProvider);

	/// <summary>Reports whether the capability value says that the server supports the feature.</summary>
	/// <param name="capability">The capability value to read.</param>
	protected abstract bool IsSupported(TCapability capability);

	private TCapability ReadObject(ref Utf8JsonReader reader)
	{
		using var document = JsonDocument.ParseValue(ref reader);

		bool? resolveProvider = JsonElementReader.TryGetProperty(document.RootElement, "resolveProvider", out JsonElement resolveProviderElement)
			? resolveProviderElement.ValueKind switch
			{
				JsonValueKind.True => true,
				JsonValueKind.False => false,
				_ => null,
			}
			: null;

		return Create(isSupported: true, resolveProvider);
	}

	private TCapability ReadUnsupported(ref Utf8JsonReader reader)
	{
		reader.Skip();
		return Create(isSupported: false, resolveProvider: null);
	}
}
