using System.Text;

namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>Provides language-independent helpers for computing and manipulating indentation text.</summary>
public static class IndentationOperations
{
	/// <summary>The largest number of columns that one indentation level or one tab stop may have.</summary>
	/// <remarks>
	/// It is the limit of the <c>IndentationSize</c> option of both editor engines,
	/// so a size within it is always applicable to an editor. <see cref="WhitespaceOperations"/>,
	/// <see cref="IndentationConversionPlanner"/> and <see cref="IndentationDetector"/> reject a larger size.
	/// </remarks>
	public static int MaxSize => 1000;

	/// <summary>The number of spaces used when spaces are requested and the indentation size is not positive.</summary>
	private const int DefaultIndentationSize = 4;

	/// <summary>Creates the indentation unit that should be appended for one extra indent level.</summary>
	/// <remarks>
	/// When converting to spaces, a non-positive <paramref name="indentationSize"/> falls back to a fixed default width
	/// instead of producing an empty unit; a host that resolves the size from a tab size passes that resolved value.
	/// </remarks>
	public static string CreateIndentationUnit(bool insertSpaces, int indentationSize)
	{
		if (!insertSpaces)
			return "\t";

		int size = indentationSize > 0 ? indentationSize : DefaultIndentationSize;

		return new string(' ', size);
	}

	/// <summary>Truncates the supplied indentation by the length of one indentation unit.</summary>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="indentation"/> or <paramref name="indentationUnit"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The truncation is by the unit length,
	/// not by matching the unit, so an indentation that lacks the unit still loses its trailing characters. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorIndentationGuide.md#indentation">editor indentation guide</see>
	/// gives the edge cases.
	/// </remarks>
	public static string TruncateIndentationByUnitLength(string indentation, string indentationUnit)
	{
		ArgumentNullException.ThrowIfNull(indentation);
		ArgumentNullException.ThrowIfNull(indentationUnit);

		if (string.IsNullOrEmpty(indentation))
			return string.Empty;

		int removeLength = indentationUnit.Length > 0 ? Math.Min(indentationUnit.Length, indentation.Length) : 1;

		return indentation[..^removeLength];
	}

	/// <summary>Builds the indentation for a line at the given relative indent level.</summary>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="currentLineIndentation"/> or <paramref name="indentationUnit"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A non-positive <paramref name="indentLevel"/> returns <paramref name="currentLineIndentation"/> unchanged
	/// rather than an empty string.
	/// </remarks>
	public static string BuildIndentation(string currentLineIndentation, string indentationUnit, int indentLevel)
	{
		ArgumentNullException.ThrowIfNull(currentLineIndentation);
		ArgumentNullException.ThrowIfNull(indentationUnit);

		if (indentLevel <= 0)
			return currentLineIndentation;

		// Compute the capacity in long so a very large indent level cannot overflow into a negative
		// hint, and clamp it so the hint can never exceed the largest representable array.
		long capacity = currentLineIndentation.Length + ((long)indentationUnit.Length * indentLevel);
		var builder = new StringBuilder((int)Math.Min(capacity, Array.MaxLength));
		builder.Append(currentLineIndentation);

		for (int i = 0; i < indentLevel; i++)
			builder.Append(indentationUnit);

		return builder.ToString();
	}

	/// <summary>
	/// Returns the indentation that a new line takes under an enter action, relative to the line above.
	/// </summary>
	/// <param name="previousLineIndentation">The leading whitespace of the line above.</param>
	/// <param name="indentationUnit">The text of one indentation level.</param>
	/// <param name="kind">
	/// How the new line differs from the line above; <see cref="EnterActionKind.IndentOutdent"/> indents the new line.
	/// </param>
	/// <returns>The indentation of the new line.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="previousLineIndentation"/> or <paramref name="indentationUnit"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="kind"/> is <see cref="EnterActionKind.LeaveUnchanged"/>, which has no indentation relative
	/// to the line above, or is not a defined value.
	/// </exception>
	/// <remarks>
	/// An outdent truncates by the unit length, as <see cref="TruncateIndentationByUnitLength"/> does.
	/// </remarks>
	public static string ApplyEnterIndent(string previousLineIndentation, string indentationUnit, EnterActionKind kind)
	{
		ArgumentNullException.ThrowIfNull(previousLineIndentation);
		ArgumentNullException.ThrowIfNull(indentationUnit);

		return kind switch
		{
			EnterActionKind.None => previousLineIndentation,
			EnterActionKind.Indent or EnterActionKind.IndentOutdent => previousLineIndentation + indentationUnit,
			EnterActionKind.Outdent => TruncateIndentationByUnitLength(previousLineIndentation, indentationUnit),

			_ => throw new ArgumentOutOfRangeException(
				nameof(kind),
				kind,
				"The enter action kind is not defined, or LeaveUnchanged, which has no indentation relative to the line above."
			),
		};
	}

	/// <summary>
	/// Returns the column that one character of leading whitespace reaches, given the column the characters
	/// before it reach.
	/// </summary>
	/// <param name="column">The column that the characters before this one reach.</param>
	/// <param name="character">
	/// A tab advances to the next tab stop, and any other character advances one column.
	/// </param>
	/// <param name="indentationSize">The number of columns between two tab stops.</param>
	/// <returns>The column that the character reaches.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="column"/> is negative, or <paramref name="indentationSize"/> is not positive
	/// or exceeds <see cref="MaxSize"/>.
	/// </exception>
	public static int AdvanceColumn(int column, char character, int indentationSize)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(column);

		LeadingIndentation.ValidateSize(indentationSize);

		return character == '\t' ? column + indentationSize - (column % indentationSize) : column + 1;
	}

	/// <summary>
	/// Returns the number of guides that a line draws for the indentation columns of its leading whitespace.
	/// </summary>
	/// <param name="columns">The indentation columns that the leading whitespace of the line reaches.</param>
	/// <param name="indentationSize">The number of columns between two tab stops.</param>
	/// <returns>
	/// One guide for each indentation level the columns reach, counting a level that is only partly reached.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="columns"/> is negative, or <paramref name="indentationSize"/> is not positive
	/// or exceeds <see cref="MaxSize"/>.
	/// </exception>
	public static int CountGuides(int columns, int indentationSize)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(columns);

		LeadingIndentation.ValidateSize(indentationSize);

		int levels = columns / indentationSize;

		return columns % indentationSize == 0 ? levels : levels + 1;
	}

	/// <summary>
	/// Returns the number of guides that a whitespace-only line draws from the content lines nearest to it.
	/// </summary>
	/// <param name="aboveColumns">
	/// The columns of the nearest content line above, or <see langword="null"/> when none is in reach.
	/// </param>
	/// <param name="belowColumns">
	/// The columns of the nearest content line below, or <see langword="null"/> when none is in reach.
	/// </param>
	/// <param name="indentationSize">The number of columns between two tab stops.</param>
	/// <returns>
	/// The number of guides of the line, which is zero when either side has no content line in reach.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// A column count is negative, or <paramref name="indentationSize"/> is not positive
	/// or exceeds <see cref="MaxSize"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// When both content lines reach the same level, the line draws the guides of that level.
	/// </para>
	/// <para>
	/// When they differ, the line draws one guide for each whole level of the shallower line, plus one for the level
	/// beneath them.
	/// </para>
	/// <para>
	/// That places the line in the block that the shallower line opens.
	/// </para>
	/// </remarks>
	public static int CountBlankLineGuides(int? aboveColumns, int? belowColumns, int indentationSize)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(aboveColumns ?? 0, nameof(aboveColumns));
		ArgumentOutOfRangeException.ThrowIfNegative(belowColumns ?? 0, nameof(belowColumns));

		LeadingIndentation.ValidateSize(indentationSize);

		if (aboveColumns is not { } above || belowColumns is not { } below)
			return 0;

		if (above == below)
			return CountGuides(below, indentationSize);

		return 1 + (Math.Min(above, below) / indentationSize);
	}

	/// <summary>
	/// Returns the level of the guide that marks the scope of a line: the block it opens, or else the block it sits in.
	/// </summary>
	/// <param name="lineGuides">The number of guides that the line draws.</param>
	/// <param name="nextLineGuides">
	/// The number of guides that the next line draws, or zero when the line is the last.
	/// </param>
	/// <returns>
	/// The zero-based level of the guide, which is the guide at the column of that level,
	/// or <see langword="null"/> when the line is in no block.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="lineGuides"/> or <paramref name="nextLineGuides"/> is negative.
	/// </exception>
	/// <remarks>
	/// A line that the next line goes deeper than opens a block, so its scope is the guide that the next line draws
	/// beyond the line's own. Any other line takes the innermost guide it draws.
	/// </remarks>
	public static int? GetActiveGuideLevel(int lineGuides, int nextLineGuides)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(lineGuides);
		ArgumentOutOfRangeException.ThrowIfNegative(nextLineGuides);

		if (nextLineGuides > lineGuides)
			return lineGuides;

		return lineGuides > 0 ? lineGuides - 1 : null;
	}
}
