using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;

namespace Nickelony.Toolkit.Commands;

/// <summary>
/// Writes and reads the text form of a request: the command id, and after a space the arguments as one JSON value.
/// </summary>
/// <remarks>
/// The arguments are written compact, with every control and non-ASCII character escaped,
/// so the text holds no line break and survives any log file or console. The id holds no whitespace,
/// which is what ends it, and no control character, which no log shows as itself.
/// </remarks>
internal static class CommandRequestText
{
	/// <summary>
	/// Whether an id is one token that prints as it is: it holds no whitespace and no control character.
	/// </summary>
	internal static bool IsValidId(string id) => !id.Any(character => char.IsWhiteSpace(character) || char.IsControl(character));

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

		commandId = trimmed[..idLength];

		if (!IsValidId(commandId))
		{
			error = "The command id holds a control character, which a log cannot show.";
			commandId = null;

			return false;
		}

		if (idLength == trimmed.Length)
			return true;

		try
		{
			using var document = JsonDocument.Parse(trimmed[idLength..]);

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
