namespace Nickelony.Toolkit.TextDiff;

/// <summary>A run of whole lines.</summary>
/// <param name="Start">The zero-based index of the first line, or of the line an empty run precedes.</param>
/// <param name="Count">The number of lines; zero when the run only marks a position.</param>
public readonly record struct LineSpan(int Start, int Count)
{
	/// <summary>The zero-based index after the last line of the run.</summary>
	public int End => Start + Count;

	/// <summary>Whether the run holds no line.</summary>
	public bool IsEmpty => Count == 0;
}
