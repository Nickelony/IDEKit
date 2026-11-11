using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Lua;

namespace Nickelony.Toolkit.Commands.Mcp.Lua;

/// <summary>Converts between JSON and the values of the Lua interpreter, in the one shape a command's arguments and answers take.</summary>
/// <remarks>
/// A table with only the keys 1 to n is a JSON array and any other table is an object, so an empty table is an empty object.
/// A number with no fraction is a JSON integer.
/// </remarks>
internal static class LuaJson
{
	private const int MaxDepth = 64;

	private const double MaxExactInteger = 9_007_199_254_740_992.0;

	private static readonly JsonWriterOptions s_writerOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	/// <summary>Converts a Lua value to a JSON element.</summary>
	/// <exception cref="InvalidOperationException">
	/// The value holds a function, a thread, a user value, a non-finite number or a table nested too deeply.
	/// </exception>
	internal static JsonElement ToElement(LuaValue value)
	{
		using JsonDocument document = JsonDocument.Parse(ToText(value));
		return document.RootElement.Clone();
	}

	/// <summary>Converts a Lua value to JSON text.</summary>
	/// <exception cref="InvalidOperationException">
	/// The value holds a function, a thread, a user value, a non-finite number or a table nested too deeply.
	/// </exception>
	internal static string ToText(LuaValue value)
	{
		using var stream = new MemoryStream();

		using (var writer = new Utf8JsonWriter(stream, s_writerOptions))
			Write(writer, value, depth: 0);

		return Encoding.UTF8.GetString(stream.ToArray());
	}

	/// <summary>Converts the JSON text of an answer to a Lua value; the text <c>Completed.</c> of a command without data is nil.</summary>
	internal static LuaValue FromText(string text)
	{
		try
		{
			using JsonDocument document = JsonDocument.Parse(text);
			return FromElement(document.RootElement);
		}
		catch (JsonException)
		{
			return LuaValue.Nil;
		}
	}

	private static LuaValue FromElement(JsonElement element)
	{
		switch (element.ValueKind)
		{
			case JsonValueKind.True:
				return new LuaValue(true);

			case JsonValueKind.False:
				return new LuaValue(false);

			case JsonValueKind.Number:
				return new LuaValue(element.GetDouble());

			case JsonValueKind.String:
				return new LuaValue(element.GetString() ?? string.Empty);

			case JsonValueKind.Array:
				var array = new LuaTable();
				double index = 1.0;

				foreach (JsonElement item in element.EnumerateArray())
					array[new LuaValue(index++)] = FromElement(item);

				return new LuaValue(array);

			case JsonValueKind.Object:
				var table = new LuaTable();

				foreach (JsonProperty property in element.EnumerateObject())
					table[new LuaValue(property.Name)] = FromElement(property.Value);

				return new LuaValue(table);

			default:
				return LuaValue.Nil;
		}
	}

	private static void Write(Utf8JsonWriter writer, LuaValue value, int depth)
	{
		if (depth > MaxDepth)
			throw new InvalidOperationException("A table nests more than 64 levels deep, or it holds itself.");

		switch (value.Type)
		{
			case LuaValueType.Nil:
				writer.WriteNullValue();
				break;

			case LuaValueType.Boolean:
				writer.WriteBooleanValue(value.Read<bool>());
				break;

			case LuaValueType.Number:
				WriteNumber(writer, value.Read<double>());
				break;

			case LuaValueType.String:
				writer.WriteStringValue(value.Read<string>());
				break;

			case LuaValueType.Table:
				WriteTable(writer, value.Read<LuaTable>(), depth);
				break;

			default:
				throw new InvalidOperationException($"A value of type {value.Type} cannot be sent to a command, because it has no JSON form.");
		}
	}

	private static void WriteNumber(Utf8JsonWriter writer, double number)
	{
		if (!double.IsFinite(number))
			throw new InvalidOperationException("A number that is not finite cannot be sent to a command, because it has no JSON form.");

		if (number == Math.Floor(number) && Math.Abs(number) <= MaxExactInteger)
			writer.WriteNumberValue((long)number);
		else
			writer.WriteNumberValue(number);
	}

	private static void WriteTable(Utf8JsonWriter writer, LuaTable table, int depth)
	{
		if (table.HashMapCount == 0 && table.ArrayLength > 0)
		{
			writer.WriteStartArray();

			for (int index = 0; index < table.ArrayLength; index++)
				Write(writer, table.GetArraySpan()[index], depth + 1);

			writer.WriteEndArray();

			return;
		}

		writer.WriteStartObject();

		LuaValue key = LuaValue.Nil;

		while (table.TryGetNext(key, out KeyValuePair<LuaValue, LuaValue> pair))
		{
			key = pair.Key;

			writer.WritePropertyName(KeyName(pair.Key));
			Write(writer, pair.Value, depth + 1);
		}

		writer.WriteEndObject();
	}

	private static string KeyName(LuaValue key)
	{
		return key.Type switch
		{
			LuaValueType.String => key.Read<string>(),
			LuaValueType.Number => key.Read<double>().ToString("R", CultureInfo.InvariantCulture),
			_ => throw new InvalidOperationException($"A table key of type {key.Type} cannot be sent to a command, because a JSON member name is text."),
		};
	}
}
