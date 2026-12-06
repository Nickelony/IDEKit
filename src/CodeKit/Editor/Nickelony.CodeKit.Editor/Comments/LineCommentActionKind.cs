namespace Nickelony.CodeKit.Editor.Comments;

/// <summary>Specifies the line-comment operation applied to lines touched by a selection.</summary>
/// <remarks>
/// The set is closed because an operation adds the delimiter, removes it, or chooses between the two.
/// </remarks>
public enum LineCommentActionKind
{
	/// <summary>Adds the line-comment delimiter to each non-whitespace selected line.</summary>
	Comment = 0,

	/// <summary>Removes the line-comment delimiter from each selected line that has one.</summary>
	Uncomment = 1,

	/// <summary>
	/// Uncomments when at least one non-whitespace selected line exists and all such lines
	/// have the delimiter; otherwise, comments the selected lines.
	/// </summary>
	Toggle = 2,
}
