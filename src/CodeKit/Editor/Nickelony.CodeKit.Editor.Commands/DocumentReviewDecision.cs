using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>What the user decided about the proposed change to one document when the review ended.</summary>
/// <param name="DocumentUri">The document the decision belongs to.</param>
/// <param name="AcceptedCount">The number of hunks the user kept, which the document now holds.</param>
/// <param name="RejectedCount">The number of hunks the user undid.</param>
/// <param name="PendingCount">
/// The number of hunks left undecided when the review closed, which the host did not apply.
/// </param>
/// <remarks>
/// A later member arrives as an optional init-only property beside the positional ones, so positional construction
/// and deconstruction keep compiling.
/// </remarks>
public sealed record DocumentReviewDecision(DocumentUri DocumentUri, int AcceptedCount, int RejectedCount, int PendingCount);
