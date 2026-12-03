namespace Nickelony.Toolkit.TextDiff;

/// <summary>One run of a three-way merge: the base lines and what each side made of them.</summary>
/// <param name="Index">
/// The position of the segment in <see cref="MergeResult.Segments"/>, which names the segment
/// to <see cref="MergeResult.Decide"/>.
/// </param>
/// <param name="Kind">Which side changed the lines.</param>
/// <param name="BaseLines">The lines of the common ancestor.</param>
/// <param name="CurrentLines">
/// What the current side holds in their place; the base lines of an unchanged segment.
/// </param>
/// <param name="IncomingLines">
/// What the incoming side holds in their place; the base lines of an unchanged segment.
/// </param>
/// <remarks>
/// Lines keep the terminators of the text they came from, and a list can be empty where a side deleted the lines.
/// </remarks>
public sealed record MergeSegment(
	int Index,
	MergeSegmentKind Kind,
	IReadOnlyList<string> BaseLines,
	IReadOnlyList<string> CurrentLines,
	IReadOnlyList<string> IncomingLines
)
{
	/// <summary>Whether the two sides disagree, so the merge cannot choose the lines.</summary>
	public bool IsConflict => Kind == MergeSegmentKind.Conflict;
}
