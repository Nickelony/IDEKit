using System.Text.Json;
using System.Text.Json.Serialization;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Converts the workspace-folders capability of the server.</summary>
/// <remarks>
/// Reading accepts the options object. A <c>changeNotifications</c> that is <see langword="true"/> or a non-empty
/// string asks for the notification, and any other value does not. A value that is no object counts as no support.
/// Writing emits the object form.
/// </remarks>
internal sealed class WorkspaceFoldersCapabilityJsonConverter : JsonConverter<WorkspaceFoldersCapability>
{
	/// <inheritdoc/>
	public override WorkspaceFoldersCapability Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		if (reader.TokenType != JsonTokenType.StartObject)
		{
			reader.Skip();
			return default;
		}

		using var document = JsonDocument.ParseValue(ref reader);
		JsonElement root = document.RootElement;

		bool supported = JsonElementReader.GetBoolean(root, "supported") == true;

		bool changeNotifications =
			JsonElementReader.TryGetProperty(root, "changeNotifications", out JsonElement changeElement)
			&& (
				changeElement.ValueKind == JsonValueKind.True
				|| (changeElement.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(changeElement.GetString()))
			);

		return new(supported, changeNotifications);
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, WorkspaceFoldersCapability value, JsonSerializerOptions options)
	{
		writer.WriteStartObject();

		writer.WriteBoolean("supported", value.Supported);
		writer.WriteBoolean("changeNotifications", value.ChangeNotifications);

		writer.WriteEndObject();
	}
}
