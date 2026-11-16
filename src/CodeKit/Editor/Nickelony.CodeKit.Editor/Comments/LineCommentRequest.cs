using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Comments;

/// <summary>Carries the inputs of a line-comment transformation.</summary>
/// <remarks>
/// The selection is zero-based within the snapshot, and offsets outside it are clamped.
/// A <see langword="default"/> instance has a <see langword="null"/> snapshot, which the planner rejects,
/// and a zero-length selection at offset zero.
/// </remarks>
public readonly record struct LineCommentRequest(
	ITextSnapshot Snapshot,
	TextRange Selection,
	CommentSyntax Syntax,
	LineCommentActionKind Action,
	LineCommentSpacingStyle Spacing
)
{
	/// <summary>
	/// Where the delimiter goes on each commented line;
	/// <see cref="LineCommentPlacementMode.AtLineIndentation"/> by default.
	/// </summary>
	public LineCommentPlacementMode Placement { get; init; }
}
