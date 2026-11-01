using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

/// <summary>Writes and reads the text form of a request: the command id, and after a space the arguments as one JSON value.</summary>
/// <remarks>
/// The arguments are written compact, with every control and non-ASCII character escaped, so the text holds no line break and survives any log
/// file or console. The id holds no whitespace, which is what ends it.
/// </remarks>
internal static class CommandRequestText
{
	internal static string ToCompactJson(JsonElement element)
	{
		var buffer = new ArrayBufferWriter<byte>();

		using (var writer = new Utf8JsonWriter(buffer))
			element.WriteTo(writer);

		return Encoding.UTF8.GetString(buffer.WrittenSpan);
	}

	/// <summary>Splits text into an id and arguments; a failure carries a message that a person can read.</summary>
	internal static bool TryParse(
		string? text,
		[NotNullWhen(true)] out string? commandId,
		out JsonElement? arguments,
		[NotNullWhen(false)] out string? error
	)
	{
		commandId = null;
		arguments = null;
		error = null;

		string trimmed = text?.Trim() ?? string.Empty;

		if (trimmed.Length == 0)
		{
			error = "The text is empty. Write a command id, and after a space its arguments as JSON.";
			return false;
		}

		// The text form is one line, and a raw line break inside the JSON would also be a second line of a log.
		if (trimmed.AsSpan().IndexOfAny('\r', '\n') >= 0)
		{
			error = "The text form is one line, and this text holds a line break.";
			return false;
		}

		int idLength = 0;

		while (idLength < trimmed.Length && !char.IsWhiteSpace(trimmed[idLength]))
			idLength++;

		if (idLength == trimmed.Length)
		{
			commandId = trimmed;
			return true;
		}

		commandId = trimmed[..idLength];

		try
		{
			using JsonDocument document = JsonDocument.Parse(trimmed[idLength..]);

			arguments = document.RootElement.Clone();

			return true;
		}
		catch (JsonException exception)
		{
			commandId = null;
			error = $"The arguments of '{trimmed[..idLength]}' are not valid JSON: {CommandJson.WithoutPosition(exception.Message)}";

			return false;
		}
	}
}
