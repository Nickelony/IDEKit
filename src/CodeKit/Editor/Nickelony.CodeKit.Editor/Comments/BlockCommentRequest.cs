using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Comments;

/// <summary>Carries the inputs of a block-comment toggle.</summary>
/// <param name="Snapshot">The text the toggle acts on.</param>
/// <param name="Selection">
/// The selection, as a range of <paramref name="Snapshot"/>; a range outside it is clamped.
/// </param>
/// <param name="Syntax">The comment syntax of the language.</param>
/// <remarks>
/// A <see langword="default"/> instance has a <see langword="null"/> snapshot, which the planner rejects.
/// </remarks>
public readonly record struct BlockCommentRequest(ITextSnapshot Snapshot, TextRange Selection, CommentSyntax Syntax);
