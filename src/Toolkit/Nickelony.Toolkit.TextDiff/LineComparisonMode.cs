namespace Nickelony.Toolkit.TextDiff;

/// <summary>
/// Selects which differences between two lines count when a diff decides whether the lines are equal.
/// </summary>
/// <remarks>
/// A mode only decides equality. A hunk still carries the lines as they are, so a revert or a stage writes the exact
/// lines of the hunk, and a line that the mode treats as equal is no hunk and keeps its own text. A line that ends
/// in a terminator is never equal to one that does not in any mode, because a stage or a revert would otherwise join
/// the last line of a text to the line that follows it. The members are ordered from the strictest to the most lenient.
/// A later release can add a mode, and the existing values keep their meaning.
/// </remarks>
public enum LineComparisonMode
{
	/// <summary>
	/// Every character takes part, including the line terminator that the caller's splitter left on the line.
	/// </summary>
	Exact = 0,

	/// <summary>Lines that differ only in their line terminator are equal.</summary>
	IgnoreLineTerminators = 1,

	/// <summary>
	/// Lines that differ only in the whitespace and the line terminator at their end are equal; only whether a line
	/// ends with a terminator is compared.
	/// </summary>
	IgnoreTrailingWhitespace = 2,

	/// <summary>
	/// Lines that differ only in the whitespace at their start and end are equal; only whether a line ends with a
	/// terminator is compared.
	/// </summary>
	IgnoreSurroundingWhitespace = 3,

	/// <summary>
	/// Lines that differ only in their whitespace are equal, wherever the whitespace sits; only whether a line ends
	/// with a terminator is compared.
	/// </summary>
	IgnoreAllWhitespace = 4,
}
