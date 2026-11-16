namespace Nickelony.Toolkit.FileSearch;

/// <summary>Maps an offset of a text to a zero-based line and a character, and reads the text of a line.</summary>
/// <remarks>
/// A line ends at a line feed, a carriage return or a carriage return and a line feed, the way the Language Server
/// Protocol counts lines.
/// </remarks>
internal sealed class LineMap
{
	private readonly string _text;
	private readonly List<int> _lineStarts = [0];

	internal LineMap(string text)
	{
		_text = text;

		for (int index = 0; index < text.Length; index++)
		{
			char character = text[index];

			if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
				index++;
			else if (character is not '\r' and not '\n')
				continue;

			_lineStarts.Add(index + 1);
		}
	}

	internal (int Line, int Character) GetPosition(int offset)
	{
		int line = _lineStarts.BinarySearch(offset);

		if (line < 0)
			line = ~line - 1;

		return (line, offset - _lineStarts[line]);
	}

	/// <summary>Gets the offset of the first character of a line.</summary>
	internal int GetLineStart(int line) => _lineStarts[line];

	/// <summary>Gets the text of a line without its line terminator.</summary>
	internal ReadOnlySpan<char> GetLineText(int line)
	{
		int start = _lineStarts[line];
		int end = line + 1 < _lineStarts.Count ? _lineStarts[line + 1] : _text.Length;

		while (end > start && _text[end - 1] is '\r' or '\n')
			end--;

		return _text.AsSpan(start, end - start);
	}
}
