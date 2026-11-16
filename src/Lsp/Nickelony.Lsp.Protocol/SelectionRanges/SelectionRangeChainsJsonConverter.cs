using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Reads the answer of <c>textDocument/selectionRange</c> and keeps the chain of each requested position at its index.
/// </summary>
/// <remarks>
/// The answer holds one chain
/// for each requested position, in the order of the request, so an entry that is <see langword="null"/> or malformed
/// reads as an empty chain (<see cref="SelectionRangePayload.Range"/> is <see langword="null"/>) instead of shifting
/// the chains after it. A root that is not an array reads as an empty array with a warning.
/// </remarks>
internal sealed class SelectionRangeChainsJsonConverter : JsonConverter<SelectionRangePayload[]>
{
	private readonly ILogger _logger;

	/// <param name="logger">The logger that receives the warning for an entry or a root that cannot be read.</param>
	public SelectionRangeChainsJsonConverter(ILogger? logger) => _logger = logger ?? NullLogger.Instance;

	/// <inheritdoc/>
	public override SelectionRangePayload[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		using var document = JsonDocument.ParseValue(ref reader);
		JsonElement root = document.RootElement;

		if (root.ValueKind != JsonValueKind.Array)
		{
			_logger.LogWarning("Ignoring a malformed selection range answer because its JSON kind {Kind} is not an array.", root.ValueKind);
			return [];
		}

		var chains = new SelectionRangePayload[root.GetArrayLength()];
		int index = 0;

		foreach (JsonElement element in root.EnumerateArray())
			chains[index++] = ReadChain(element, options);

		return chains;
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, SelectionRangePayload[] value, JsonSerializerOptions options)
	{
		writer.WriteStartArray();

		foreach (SelectionRangePayload chain in value)
			JsonSerializer.Serialize(writer, chain, options);

		writer.WriteEndArray();
	}

	private SelectionRangePayload ReadChain(JsonElement element, JsonSerializerOptions options)
	{
		try
		{
			if (element.Deserialize<SelectionRangePayload>(options) is { } chain)
				return chain;
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			_logger.LogWarning(exception, "A selection range chain is malformed; answering an empty chain for that position.");
			return new SelectionRangePayload(Range: null);
		}

		_logger.LogWarning("A selection range chain is null; answering an empty chain for that position.");
		return new SelectionRangePayload(Range: null);
	}
}
