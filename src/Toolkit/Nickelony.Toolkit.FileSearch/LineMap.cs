using Nickelony.Toolkit.TextFiles;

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

		int offset = 0;

		while (LineTerminatorOperations.IndexOfTerminator(text.AsSpan(offset)) is var found and >= 0)
		{
			int terminator = offset + found;

			offset = terminator + LineTerminatorOperations.GetTerminatorLength(text, terminator);
			_lineStarts.Add(offset);
		}
	}

	internal (int Line, int Character) GetPosition(int offset)
	{
		int line = _lineStarts.BinarySearch(offset);

		if (line < 0)
			line = ~line - 1;

		return (line, offset - _lineStarts[line]);
	}

	/// <summary>Returns the offset of the first character of a line.</summary>
	internal int GetLineStart(int line) => _lineStarts[line];

	/// <summary>Returns the text of a line without its line terminator.</summary>
	internal ReadOnlySpan<char> GetLineText(int line)
	{
		int start = _lineStarts[line];
		int end = line + 1 < _lineStarts.Count ? _lineStarts[line + 1] : _text.Length;

		while (end > start && LineTerminatorOperations.IsTerminator(_text[end - 1]))
			end--;

		return _text.AsSpan(start, end - start);
	}
}
