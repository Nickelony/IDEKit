namespace Nickelony.Toolkit.TextDiff;

/// <summary>Splits text into lines that keep their line terminators, so the lines concatenate to the text.</summary>
/// <remarks>
/// A terminator is LF, CRLF or a lone CR. The final line is always returned, so empty text is one empty line and text that ends with a terminator
/// ends with an empty line, as an editor counts the lines of a document.
/// </remarks>
internal static class LineSplitter
{
	internal static string[] Split(string text)
	{
		List<string> lines = [];
		int lineStart = 0;

		for (int index = 0; index < text.Length; index++)
		{
			char character = text[index];

			if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
				index++;
			else if (character != '\r' && character != '\n')
				continue;

			lines.Add(text[lineStart..(index + 1)]);
			lineStart = index + 1;
		}

		lines.Add(text[lineStart..]);

		return [.. lines];
	}
}
