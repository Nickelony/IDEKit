using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Converts a <see cref="FileSystemWatcherPayload"/>.</summary>
/// <remarks>
/// Reading accepts the string form and the relative-pattern form of <c>globPattern</c>, whose base is a URI
/// or a workspace folder, and a kind that is absent or not a number counts as every kind. Writing emits the string form
/// for a pattern without a base.
/// </remarks>
internal sealed class FileSystemWatcherPayloadJsonConverter : JsonConverter<FileSystemWatcherPayload>
{
	private const WatchKinds AllKinds = WatchKinds.Create | WatchKinds.Change | WatchKinds.Delete;

	/// <inheritdoc/>
	public override FileSystemWatcherPayload Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		using var document = JsonDocument.ParseValue(ref reader);
		JsonElement root = document.RootElement;

		WatchKinds kind =
			JsonElementReader.TryGetProperty(root, "kind", out JsonElement kindElement)
			&& kindElement.ValueKind == JsonValueKind.Number
			&& kindElement.TryGetInt32(out int kindValue)
				? (WatchKinds)kindValue
				: AllKinds;

		if (!JsonElementReader.TryGetProperty(root, "globPattern", out JsonElement glob))
			return new(string.Empty, BaseUri: null, kind);

		if (glob.ValueKind == JsonValueKind.String)
			return new(glob.GetString() ?? string.Empty, BaseUri: null, kind);

		string pattern = JsonElementReader.GetString(glob, "pattern") ?? string.Empty;

		string? baseUri = JsonElementReader.TryGetProperty(glob, "baseUri", out JsonElement baseElement)
			? baseElement.ValueKind == JsonValueKind.String
				? baseElement.GetString()
				: JsonElementReader.GetString(baseElement, "uri")
			: null;

		return new(pattern, baseUri, kind);
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, FileSystemWatcherPayload value, JsonSerializerOptions options)
	{
		writer.WriteStartObject();

		if (value.BaseUri is null)
		{
			writer.WriteString("globPattern", value.Pattern);
		}
		else
		{
			writer.WriteStartObject("globPattern");

			writer.WriteString("baseUri", value.BaseUri);
			writer.WriteString("pattern", value.Pattern);

			writer.WriteEndObject();
		}

		writer.WriteNumber("kind", (int)value.Kind);
		writer.WriteEndObject();
	}
}
