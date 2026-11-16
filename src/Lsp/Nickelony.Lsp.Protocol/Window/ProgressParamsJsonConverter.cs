using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Converts the parameters of a <c>$/progress</c> notification that carry a work-done progress report.
/// </summary>
/// <remarks>
/// Reading yields <see langword="null"/> for parameters that carry no work-done report, such as a partial-result value,
/// so the converter never throws for a payload that is well-formed JSON. Writing spells the token as a string.
/// </remarks>
internal sealed class ProgressParamsJsonConverter : JsonConverter<ProgressParams>
{
	/// <inheritdoc/>
	public override ProgressParams? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		using var document = JsonDocument.ParseValue(ref reader);
		JsonElement element = document.RootElement;

		if (!JsonElementReader.TryGetProperty(element, "token", out JsonElement tokenElement))
			return null;

		string? token = tokenElement.ValueKind switch
		{
			JsonValueKind.String => tokenElement.GetString(),
			JsonValueKind.Number when tokenElement.TryGetInt64(out long number) => number.ToString(CultureInfo.InvariantCulture),
			_ => null,
		};

		if (string.IsNullOrEmpty(token) || !JsonElementReader.TryGetProperty(element, "value", out JsonElement value))
			return null;

		string? kind = JsonElementReader.GetString(value, "kind");

		if (kind is not ("begin" or "report" or "end"))
			return null;

		int? percentage =
			JsonElementReader.TryGetProperty(value, "percentage", out JsonElement percentageElement)
			&& percentageElement.ValueKind == JsonValueKind.Number
			&& percentageElement.TryGetInt32(out int percentageValue)
				? percentageValue
				: null;

		return new ProgressParams(
			token,

			new WorkDoneProgressPayload(
				kind,
				Title: JsonElementReader.GetString(value, "title"),
				Message: JsonElementReader.GetString(value, "message"),
				percentage
			)
		);
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, ProgressParams value, JsonSerializerOptions options)
	{
		writer.WriteStartObject();
		writer.WriteString("token", value.Token);
		writer.WriteStartObject("value");
		writer.WriteString("kind", value.Value.Kind);

		if (value.Value.Title is { } title)
			writer.WriteString("title", title);

		if (value.Value.Message is { } message)
			writer.WriteString("message", message);

		if (value.Value.Percentage is { } percentage)
			writer.WriteNumber("percentage", percentage);

		writer.WriteEndObject();
		writer.WriteEndObject();
	}
}
