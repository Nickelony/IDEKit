using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>The state of one reviewed document: the text it holds, the text still proposed, and the hunks between them.</summary>
/// <param name="DocumentUri">The reviewed document.</param>
/// <param name="OriginalText">
/// The text the document held when the review started or last diffed it again, which <see cref="ChangeReviewSession.RevertAcceptedAsync"/> restores.
/// </param>
/// <param name="CurrentText">The text the document holds now, as far as the review knows.</param>
/// <param name="ProposedText">The text the document gets if the person accepts every pending hunk.</param>
/// <param name="Diff">
/// The pending hunks, from <paramref name="CurrentText"/> as the original side to <paramref name="ProposedText"/> as the modified side.
/// </param>
/// <param name="AcceptedHunkCount">The number of hunks the person accepted.</param>
/// <param name="RejectedHunkCount">The number of hunks the person rejected.</param>
/// <remarks>
/// The record is a snapshot: an action of the session produces a new one, and the earlier ones keep their values.
/// </remarks>
public sealed record ChangeReviewDocument(
	DocumentUri DocumentUri,
	string OriginalText,
	string CurrentText,
	string ProposedText,
	DiffResult Diff,
	int AcceptedHunkCount,
	int RejectedHunkCount
)
{
	/// <summary>Whether no hunk is pending, so the person settled the whole proposal for this document.</summary>
	public bool IsResolved => !Diff.HasChanges;
}
