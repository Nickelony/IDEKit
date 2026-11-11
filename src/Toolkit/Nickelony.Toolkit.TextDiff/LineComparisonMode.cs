namespace Nickelony.Toolkit.TextDiff;

/// <summary>Selects which differences between two lines count when a diff decides whether the lines are equal.</summary>
/// <remarks>
/// A mode only decides equality. A hunk still carries the lines as they are, so a revert or a stage restores the exact text. The members are ordered
/// from the strictest to the most lenient.
/// </remarks>
public enum LineComparisonMode
{
	/// <summary>Every character takes part, including the line terminator that the caller's splitter left on the line.</summary>
	Exact = 0,

	/// <summary>Lines that differ only in their line terminator are equal.</summary>
	IgnoreLineTerminators = 1,

	/// <summary>Lines that differ only in the whitespace and the line terminator at their end are equal.</summary>
	IgnoreTrailingWhitespace = 2,

	/// <summary>Lines that differ only in the whitespace at their start and end are equal.</summary>
	IgnoreSurroundingWhitespace = 3,

	/// <summary>Lines that differ only in their whitespace are equal, wherever the whitespace sits.</summary>
	IgnoreAllWhitespace = 4,
}
