using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Lua;

namespace Nickelony.Toolkit.Commands.Mcp.Lua;

/// <summary>
/// Converts between JSON and the values of the Lua interpreter, in the one shape a command's arguments
/// and answers take.
/// </summary>
/// <remarks>
/// A table with only the keys 1 to n is a JSON array and any other table is an object, so an empty
/// table is an empty object. A number with no fraction is a JSON integer. A conversion to JSON stops at a byte bound
/// that it checks as it writes, because a table that holds one table twice has more paths than nodes and the written
/// text can be exponentially larger than the value in memory.
/// </remarks>
internal static class LuaJson
{
	private const int MaxDepth = 64;

	private const int NodesBetweenCancellationChecks = 256;

	private const double MaxExactInteger = 9_007_199_254_740_992.0;

	private static readonly JsonWriterOptions s_writerOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	/// <summary>Converts a Lua value to a JSON element.</summary>
	/// <param name="value">The value to convert.</param>
	/// <param name="maxBytes">The most bytes of JSON text the value may write.</param>
	/// <param name="cancellationToken">A token that can cancel the conversion.</param>
	/// <exception cref="InvalidOperationException">
	/// The value holds a function, a thread, a user value, a non-finite number, a table nested too deeply
	/// or more than <paramref name="maxBytes"/> bytes of JSON.
	/// </exception>
	internal static JsonElement ToElement(LuaValue value, int maxBytes, CancellationToken cancellationToken)
	{
		using var document = JsonDocument.Parse(ToText(value, maxBytes, cancellationToken));
		return document.RootElement.Clone();
	}

	/// <summary>Converts a Lua value to JSON text.</summary>
	/// <param name="value">The value to convert.</param>
	/// <param name="maxBytes">The most bytes of JSON text the value may write.</param>
	/// <param name="cancellationToken">A token that can cancel the conversion.</param>
	/// <exception cref="InvalidOperationException">
	/// The value holds a function, a thread, a user value, a non-finite number, a table nested too deeply
	/// or more than <paramref name="maxBytes"/> bytes of JSON.
	/// </exception>
	internal static string ToText(LuaValue value, int maxBytes, CancellationToken cancellationToken)
	{
		var buffer = new ArrayBufferWriter<byte>();

		using (var writer = new Utf8JsonWriter(buffer, s_writerOptions))
			Write(writer, value, budget: new WriteBudget(maxBytes, cancellationToken), depth: 0);

		// The walk checks the bytes written before each node, so the last node is checked here.
		if (buffer.WrittenCount > maxBytes)
			throw TooLarge(maxBytes);

		return Encoding.UTF8.GetString(buffer.WrittenSpan);
	}

	/// <summary>
	/// Converts the JSON text of an answer to a Lua value; the text <c>Completed.</c> of a command without data is nil.
	/// </summary>
	internal static LuaValue FromText(string text)
	{
		try
		{
			using var document = JsonDocument.Parse(text);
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

	private static void Write(Utf8JsonWriter writer, LuaValue value, WriteBudget budget, int depth)
	{
		if (depth > MaxDepth)
			throw new InvalidOperationException("A table nests more than 64 levels deep, or it holds itself.");

		budget.Count(writer);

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
				WriteTable(writer, table: value.Read<LuaTable>(), budget, depth);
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

	private static void WriteTable(Utf8JsonWriter writer, LuaTable table, WriteBudget budget, int depth)
	{
		if (table.HashMapCount == 0 && table.ArrayLength > 0)
		{
			writer.WriteStartArray();

			for (int index = 0; index < table.ArrayLength; index++)
				Write(writer, value: table.GetArraySpan()[index], budget, depth: depth + 1);

			writer.WriteEndArray();

			return;
		}

		writer.WriteStartObject();

		LuaValue key = LuaValue.Nil;

		while (table.TryGetNext(key, out KeyValuePair<LuaValue, LuaValue> pair))
		{
			key = pair.Key;

			writer.WritePropertyName(KeyName(pair.Key));
			Write(writer, value: pair.Value, budget, depth: depth + 1);
		}

		writer.WriteEndObject();
	}

	private static string KeyName(LuaValue key)
	{
		return key.Type switch
		{
			LuaValueType.String => key.Read<string>(),
			LuaValueType.Number => key.Read<double>().ToString("R", CultureInfo.InvariantCulture),

			_ => throw new InvalidOperationException(
				$"A table key of type {key.Type} cannot be sent to a command, because a JSON member name is text."
			),
		};
	}

	private static InvalidOperationException TooLarge(int maxBytes) =>
		new($"The value is larger than {maxBytes} bytes of JSON, so it cannot be sent.");

	// Every node writes at least one byte, so the byte bound also bounds the number of nodes the walk visits.
	private sealed class WriteBudget(int maxBytes, CancellationToken cancellationToken)
	{
		private int _nodes;

		internal void Count(Utf8JsonWriter writer)
		{
			if (writer.BytesCommitted + writer.BytesPending > maxBytes)
				throw TooLarge(maxBytes);

			if (++_nodes % NodesBetweenCancellationChecks == 0)
				cancellationToken.ThrowIfCancellationRequested();
		}
	}
}
