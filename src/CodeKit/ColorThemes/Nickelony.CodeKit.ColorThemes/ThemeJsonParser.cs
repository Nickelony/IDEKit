using System.Text;
using System.Text.Json;

namespace Nickelony.CodeKit.ColorThemes;

/// <summary>
/// Reads the JSON of a theme file, with comments and trailing commas, into nodes that remember where each value starts.
/// </summary>
internal static class ThemeJsonParser
{
	private static readonly JsonReaderOptions s_options = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

	/// <summary>Reads the root value of UTF-8 text.</summary>
	/// <param name="utf8">The text without a byte order mark.</param>
	/// <param name="filePath">
	/// The file that holds the text, or <see langword="null"/> when it came from a string.
	/// </param>
	/// <exception cref="ColorThemeFormatException">
	/// The text is not JSON; the issue holds the place of the first fault.
	/// </exception>
	internal static ThemeJsonNode Parse(ReadOnlySpan<byte> utf8, string? filePath)
	{
		try
		{
			var reader = new Utf8JsonReader(utf8, s_options);

			if (!reader.Read())
				throw new ColorThemeFormatException(CreateIssue(utf8, filePath, offset: 0, message: "The file holds no JSON value."));

			ThemeJsonNode root = ReadValue(ref reader);

			// A second value after the root makes the reader throw, and a read that finds none ends the text.
			reader.Read();

			return root;
		}
		catch (JsonException exception)
		{
			long offset = exception.LineNumber is { } lineIndex && exception.BytePositionInLine is { } position ? OffsetOf(utf8, lineIndex, position) : 0;
			throw new ColorThemeFormatException(CreateIssue(utf8, filePath, offset, message: FirstSentence(exception.Message)));
		}
	}

	/// <summary>Creates the issue of a problem that starts at a byte offset of the text.</summary>
	internal static ColorThemeIssue CreateIssue(ReadOnlySpan<byte> utf8, string? filePath, long offset, string message)
	{
		int lineNumber = 1;
		long lineStart = 0;

		for (long index = 0; index < offset && index < utf8.Length; index++)
		{
			if (utf8[(int)index] == (byte)'\n')
			{
				lineNumber++;
				lineStart = index + 1;
			}
		}

		long end = Math.Min(offset, utf8.Length);
		int columnNumber = Encoding.UTF8.GetCharCount(utf8[(int)lineStart..(int)end]) + 1;

		return new ColorThemeIssue(message, filePath, lineNumber, ColumnNumber: columnNumber);
	}

	// The reader counts lines by the line feeds it has passed and the position within the line in bytes.
	private static long OffsetOf(ReadOnlySpan<byte> utf8, long lineIndex, long bytePositionInLine)
	{
		long lineStart = 0;

		for (long index = 0, currentLineIndex = 0; index < utf8.Length && currentLineIndex < lineIndex; index++)
		{
			if (utf8[(int)index] == (byte)'\n')
			{
				currentLineIndex++;
				lineStart = index + 1;
			}
		}

		return lineStart + bytePositionInLine;
	}

	// A message of the reader ends with the path, the line and the byte position, which the issue carries itself.
	private static string FirstSentence(string message)
	{
		int path = message.IndexOf(" Path:", StringComparison.Ordinal);
		int line = message.IndexOf(" LineNumber:", StringComparison.Ordinal);
		int cut = path >= 0 && line >= 0 ? Math.Min(path, line) : Math.Max(path, line);

		return (cut < 0 ? message : message[..cut]).Trim();
	}

	private static ThemeJsonNode ReadValue(ref Utf8JsonReader reader)
	{
		long offset = reader.TokenStartIndex;

		switch (reader.TokenType)
		{
			case JsonTokenType.StartObject:
			{
				List<ThemeJsonEntry> members = [];

				while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
				{
					string name = reader.GetString() ?? string.Empty;
					long nameOffset = reader.TokenStartIndex;

					reader.Read();
					members.Add(new ThemeJsonEntry(name, nameOffset, ReadValue(ref reader)));
				}

				return ThemeJsonNode.CreateObject(offset, members);
			}

			case JsonTokenType.StartArray:
			{
				List<ThemeJsonNode> items = [];

				while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
					items.Add(ReadValue(ref reader));

				return ThemeJsonNode.CreateArray(offset, items);
			}

			case JsonTokenType.String:
				return ThemeJsonNode.CreateString(offset, reader.GetString() ?? string.Empty);

			default:
				return ThemeJsonNode.CreateLiteral(offset, Encoding.UTF8.GetString(reader.ValueSpan));
		}
	}
}
