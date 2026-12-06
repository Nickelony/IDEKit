namespace Nickelony.CodeKit.Editor.Scanning;

/// <summary>Identifies the kind of a comment described by a <see cref="CommentSpan"/>.</summary>
/// <remarks>
/// The set is closed because a comment ends at the end of its line or at a closing delimiter, so a
/// <see langword="switch"/> over it needs no default branch.
/// </remarks>
public enum CommentKind
{
	/// <summary>
	/// A comment that runs to the next line terminator; see <see cref="CommentSpan"/> for the span absorption rules.
	/// </summary>
	Line = 0,

	/// <summary>A comment delimited by an opener and a closer, or by the end of the text when unclosed.</summary>
	Block = 1,
}
