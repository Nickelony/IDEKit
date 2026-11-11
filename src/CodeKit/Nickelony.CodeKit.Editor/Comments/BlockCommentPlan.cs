using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Comments;

/// <summary>The edits of a block-comment toggle and the selection to apply after them.</summary>
/// <param name="Edits">The edits, in offsets of the snapshot the planner read; they do not overlap.</param>
/// <param name="Selection">The selection in the edited text, which is the comment or the text it held.</param>
public readonly record struct BlockCommentPlan(IReadOnlyList<TextIncrementalEdit> Edits, TextRange Selection);
