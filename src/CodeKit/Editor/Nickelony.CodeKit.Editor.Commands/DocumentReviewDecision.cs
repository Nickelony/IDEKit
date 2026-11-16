using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>What the person decided about the proposed change to one document when the review ended.</summary>
/// <param name="DocumentUri">The document the decision belongs to.</param>
/// <param name="Accepted">The number of hunks the person kept, which the document now holds.</param>
/// <param name="Rejected">The number of hunks the person undid.</param>
/// <param name="Pending">
/// The number of hunks left undecided when the review closed, which the host did not apply.
/// </param>
public sealed record DocumentReviewDecision(DocumentUri DocumentUri, int Accepted, int Rejected, int Pending);
