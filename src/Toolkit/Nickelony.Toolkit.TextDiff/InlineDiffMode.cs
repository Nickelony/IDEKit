namespace Nickelony.Toolkit.TextDiff;

/// <summary>Selects the unit that the intra-line diff of a changed hunk compares.</summary>
/// <remarks>A later release can add a mode, and the existing values keep their meaning.</remarks>
public enum InlineDiffMode
{
	/// <summary>
	/// Words, runs of whitespace and single punctuation characters, so a changed identifier is one change.
	/// </summary>
	Word = 0,

	/// <summary>Single characters, so a changed identifier highlights only the characters that differ.</summary>
	Character = 1,
}
