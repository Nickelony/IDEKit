namespace Nickelony.Toolkit.QuickPick;

/// <summary>
/// A line, and optionally a one-based column, that a user typed as <c>line</c> or <c>line:column</c>.
/// </summary>
/// <param name="LineNumber">
/// The line as typed: a positive line is one-based from the start of the document, and a negative line counts
/// from its end, so <c>-1</c> is the last line. A mode resolves it with <see cref="ResolveLine(int)"/>.
/// </param>
/// <param name="ColumnNumber">The column, or <see langword="null"/> when the text named none.</param>
/// <remarks>
/// The go to line mode reads its query with <see cref="TryParse"/>, and a files mode reads the position after a file
/// name with it, so both accept the same text.
/// </remarks>
public readonly record struct LineColumnQuery(int LineNumber, int? ColumnNumber)
{
	private static readonly char[] s_separators = [':', ',', '#'];

	/// <summary>
	/// Reads <c>line</c> or <c>line:column</c>, where the separator is <c>:</c>, <c>,</c> or <c>#</c>.
	/// </summary>
	/// <param name="text">The text to read.</param>
	/// <param name="query">
	/// The line and column when the method returns <see langword="true"/>; otherwise, <see langword="default"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the text is a line, or a line and a column; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// A line is a run of decimal digits that a minus sign may precede, and a column is a run of decimal digits.
	/// The whitespace around a number is ignored. A number whose magnitude is past the largest <see cref="int"/> counts
	/// as that largest magnitude. An empty column, as in <c>12:</c>, is no column. Anything else, such as a plus sign,
	/// a minus sign on a column, a third number or a letter, is no position.
	/// </remarks>
	public static bool TryParse(string? text, out LineColumnQuery query)
	{
		query = default;

		if (text is null)
			return false;

		string[] parts = text.Split(s_separators);

		if (parts.Length > 2 || !TryParseNumber(parts[0], allowSign: true, out int lineNumber))
			return false;

		if (parts.Length == 1 || parts[1].Trim().Length == 0)
		{
			query = new LineColumnQuery(lineNumber, ColumnNumber: null);
			return true;
		}

		if (!TryParseNumber(parts[1], allowSign: false, out int columnNumber))
			return false;

		query = new LineColumnQuery(lineNumber, columnNumber);

		return true;
	}

	/// <summary>Resolves the typed line to a one-based line of a document, clamped to the document.</summary>
	/// <param name="lineCount">The number of lines of the document; a smaller count than one counts as one.</param>
	/// <returns>The line from <c>1</c> to <paramref name="lineCount"/>, by the rule of <see cref="ResolveLine(int, int)"/>.</returns>
	public int ResolveLine(int lineCount) => ResolveLine(LineNumber, lineCount);

	/// <summary>Resolves a typed line to a one-based line of a document, clamped to the document.</summary>
	/// <param name="lineNumber">The line as typed, as <see cref="LineNumber"/> holds it.</param>
	/// <param name="lineCount">The number of lines of the document; a smaller count than one counts as one.</param>
	/// <returns>
	/// The line from <c>1</c> to <paramref name="lineCount"/>: a line past the end resolves to the last, a line of zero
	/// to the first, and a negative line counts back from the end, to the first when it reaches past the start.
	/// </returns>
	public static int ResolveLine(int lineNumber, int lineCount)
	{
		long count = Math.Max(1, lineCount);
		long fromStart = lineNumber < 0 ? count + 1 + lineNumber : lineNumber;

		return (int)Math.Clamp(fromStart, 1L, count);
	}

	// Digits only, saturating at the largest int in magnitude, so a number that does not fit still means "the end".
	private static bool TryParseNumber(string text, bool allowSign, out int value)
	{
		value = 0;

		ReadOnlySpan<char> digits = text.AsSpan().Trim();
		bool negative = allowSign && !digits.IsEmpty && digits[0] == '-';

		if (negative)
			digits = digits[1..];

		if (digits.IsEmpty)
			return false;

		long accumulated = 0;

		foreach (char digit in digits)
		{
			if (digit is < '0' or > '9')
				return false;

			accumulated = Math.Min(int.MaxValue, (accumulated * 10) + (digit - '0'));
		}

		value = negative ? -(int)accumulated : (int)accumulated;

		return true;
	}
}
