using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>
/// Finds the line whose block a conversion of indentation could change, in a language whose blocks are its indentation.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A conversion keeps the columns that the editor shows. A reader that decides the blocks from the indentation,
/// such as the tokenizer of Python, counts a tab as eight columns when it orders two lines.
/// </description>
/// </item>
/// <item>
/// <description>
/// A line whose indentation holds a tab is at risk in both directions when the editor's
/// tab is wider than eight columns, or narrower with a tab after a space, because the reader then orders it differently
/// from the editor.
/// </description>
/// </item>
/// <item>
/// <description>
/// Converting to tabs puts a whole number of tabs in front of the spaces that remain. A line that opens
/// a block at a column that is not a whole number of levels deep then reads deeper than it was, and so do the lines
/// of its block.
/// </description>
/// </item>
/// <item>
/// <description>
/// A line that opens no block is at risk only through the first rule, and a literal line is no block's.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal static class IndentationBlockProbe
{
	private const int ReaderTabWidth = 8;

	/// <summary>Finds the first line that a conversion could move into another block.</summary>
	/// <param name="snapshot">The text that the conversion starts from.</param>
	/// <param name="tabSize">
	/// The number of columns per tab stop of the editor, which is also the width of a level.
	/// </param>
	/// <param name="toTabs">
	/// <see langword="true"/> for the conversion to tabs; <see langword="false"/> for the conversion to spaces.
	/// </param>
	/// <param name="literalLineNumbers">The one-based numbers of the lines that are no block's.</param>
	/// <param name="blockWords">The words that open a block.</param>
	/// <returns>The one-based number of the line, or <see langword="null"/> when no line is at risk.</returns>
	internal static int? FindFirstLineNumber(
		ITextSnapshot snapshot,
		int tabSize,
		bool toTabs,
		IReadOnlySet<int> literalLineNumbers,
		IReadOnlySet<string> blockWords
	)
	{
		foreach (ITextLine line in snapshot.Lines)
		{
			if (literalLineNumbers.Contains(line.LineNumber))
				continue;

			int indentLength = 0;

			while (indentLength < line.Length && WhitespaceScan.IsSpaceOrTab(snapshot.GetCharAt(line.Offset + indentLength)))
				indentLength++;

			// A line of whitespace only has no block, and a line without indentation converts to itself.
			if (indentLength == 0 || indentLength == line.Length)
				continue;

			string indentation = snapshot.GetText(line.Offset, indentLength);

			if (ReadsTabsApart(indentation, tabSize))
				return line.LineNumber;

			if (toTabs && Columns(indentation, tabSize) % tabSize != 0 && OpensBlock(snapshot, line, indentLength, blockWords))
				return line.LineNumber;
		}

		return null;
	}

	// The editor's tab and the reader's tab order this indentation alike only when every tab comes before the first space and the tab is not wider
	// than the reader's: tabs ahead of spaces measure in between the two widths, so the order of the lines holds.
	private static bool ReadsTabsApart(string indentation, int tabSize) =>
		tabSize != ReaderTabWidth && indentation.Contains('\t') && (tabSize > ReaderTabWidth || indentation.TrimStart('\t').Contains('\t'));

	private static int Columns(string indentation, int tabSize)
	{
		int column = 0;

		foreach (char character in indentation)
			column = IndentationOperations.AdvanceColumn(column, character, tabSize);

		return column;
	}

	private static bool OpensBlock(ITextSnapshot snapshot, ITextLine line, int indentLength, IReadOnlySet<string> blockWords)
	{
		int start = line.Offset + indentLength;
		int end = start;
		int lineEnd = line.Offset + line.Length;

		while (end < lineEnd && IsWordCharacter(snapshot.GetCharAt(end)))
			end++;

		return end > start && blockWords.Contains(snapshot.GetText(start, end - start));
	}

	private static bool IsWordCharacter(char character) => char.IsLetterOrDigit(character) || character == '_';
}
