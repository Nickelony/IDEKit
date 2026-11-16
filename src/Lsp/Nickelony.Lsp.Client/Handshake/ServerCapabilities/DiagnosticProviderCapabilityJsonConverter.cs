using System.Text.Json;
using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Converts the <c>diagnosticProvider</c> capability and the options of a <c>textDocument/diagnostic</c> registration.
/// </summary>
/// <remarks>
/// Reading accepts a boolean or an options object; a non-string <c>identifier</c>
/// counts as absent, and a <c>workspaceDiagnostics</c> that is not <see langword="true"/> counts as false.
/// Writing emits the boolean form.
/// </remarks>
internal sealed class DiagnosticProviderCapabilityJsonConverter : JsonConverter<DiagnosticProviderCapability>
{
	/// <inheritdoc/>
	public override DiagnosticProviderCapability Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		switch (reader.TokenType)
		{
			case JsonTokenType.True:
				return new(IsSupported: true, Identifier: null);

			case JsonTokenType.StartObject:
				using (var document = JsonDocument.ParseValue(ref reader))
				{
					bool workspaceDiagnostics =
						JsonElementReader.TryGetProperty(document.RootElement, "workspaceDiagnostics", out JsonElement flag)
						&& flag.ValueKind == JsonValueKind.True;

					return new(IsSupported: true, JsonElementReader.GetString(document.RootElement, "identifier"), workspaceDiagnostics);
				}

			case JsonTokenType.Null:
				return default;

			default:
				reader.Skip();
				return default;
		}
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, DiagnosticProviderCapability value, JsonSerializerOptions options) =>
		writer.WriteBooleanValue(value.IsSupported);
}
