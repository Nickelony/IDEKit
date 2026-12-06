using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>Maps an offset through the edits of an indentation conversion by visual column.</summary>
/// <remarks>
/// A conversion replaces the leading whitespace of a line with whitespace
/// of the same width, so an offset inside it keeps its column. An offset outside every replaced indentation maps
/// as <see cref="PreparedTextEdits.MapOffset(int)"/> does.
/// </remarks>
public static class IndentationCaretMapper
{
	/// <summary>
	/// Maps an offset of the text before a conversion into the converted text, so a position inside a replaced
	/// indentation keeps its visual column.
	/// </summary>
	/// <param name="edits">The edits of the conversion, prepared against <paramref name="before"/>.</param>
	/// <param name="before">The text the edits were prepared against.</param>
	/// <param name="offset">The offset in <paramref name="before"/> to map.</param>
	/// <param name="indentationSize">The number of columns between two tab stops.</param>
	/// <returns>The offset in the edited text.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="edits"/> or <paramref name="before"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="offset"/> is negative or beyond <paramref name="before"/>,
	/// or <paramref name="indentationSize"/> is not positive or exceeds <see cref="IndentationOperations.MaxSize"/>.
	/// </exception>
	/// <remarks>
	/// An offset at either end of a replaced indentation, or inside it, takes the new indentation up to the column
	/// that the old text reached, and a column that falls inside a tab stops before that tab. The column of the old
	/// text counts a tab up to the next tab stop.
	/// </remarks>
	public static int MapOffset(PreparedTextEdits edits, ITextSnapshot before, int offset, int indentationSize)
	{
		ArgumentNullException.ThrowIfNull(edits);
		ArgumentNullException.ThrowIfNull(before);

		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, before.TextLength);

		LeadingIndentation.ValidateSize(indentationSize);

		foreach (TextEditOperation operation in edits.Operations)
		{
			TextRange replaced = operation.Range;

			if (replaced.IsEmpty || offset < replaced.Offset || offset > replaced.EndOffset)
				continue;

			int column = 0;

			for (int index = replaced.Offset; index < offset; index++)
				column = IndentationOperations.AdvanceColumn(column, before.GetCharAt(index), indentationSize);

			return edits.MapOffset(replaced.Offset) + CountCharactersWithin(operation.NewText, column, indentationSize);
		}

		return edits.MapOffset(offset);
	}

	/// <summary>Returns the length of the longest prefix of the indentation that stays within a column.</summary>
	private static int CountCharactersWithin(string indentation, int column, int indentationSize)
	{
		int reached = 0;
		int length = 0;

		while (length < indentation.Length)
		{
			int next = IndentationOperations.AdvanceColumn(reached, indentation[length], indentationSize);

			if (next > column)
				break;

			reached = next;
			length++;
		}

		return length;
	}
}
