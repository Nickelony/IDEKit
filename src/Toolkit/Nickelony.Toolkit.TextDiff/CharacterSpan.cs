namespace Nickelony.Toolkit.TextDiff;

/// <summary>A run of characters, as an offset into the text of one side of a diff.</summary>
/// <param name="Start">The zero-based offset of the first character, or of the character an empty run precedes.</param>
/// <param name="Length">The number of characters; zero when the run only marks a position.</param>
public readonly record struct CharacterSpan(int Start, int Length)
{
	/// <summary>The offset after the last character of the run.</summary>
	public int End => Start + Length;

	/// <summary>Whether the run holds no character.</summary>
	public bool IsEmpty => Length == 0;
}
