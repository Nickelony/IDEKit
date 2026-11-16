using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Converts a <see cref="TraceValue"/> to and from the lower-case string of the protocol.</summary>
/// <remarks>
/// Reading maps an unknown string, and any token that is not a string, to <see cref="TraceValue.Off"/> without failing
/// the payload.
/// </remarks>
internal sealed class TraceValueJsonConverter : JsonConverter<TraceValue>
{
	/// <inheritdoc/>
	public override TraceValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		if (reader.TokenType != JsonTokenType.String)
		{
			reader.Skip();
			return TraceValue.Off;
		}

		return reader.GetString() switch
		{
			"messages" => TraceValue.Messages,
			"verbose" => TraceValue.Verbose,
			_ => TraceValue.Off,
		};
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, TraceValue value, JsonSerializerOptions options)
	{
		writer.WriteStringValue(
			value switch
			{
				TraceValue.Messages => "messages",
				TraceValue.Verbose => "verbose",
				_ => "off",
			}
		);
	}
}
