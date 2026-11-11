using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>Contains how an action of a <see cref="ChangeReviewSession"/> ended.</summary>
/// <param name="Outcome">How the action ended.</param>
/// <param name="DocumentUri">The document the action stopped at, or <see langword="null"/> when it completed.</param>
public sealed record ChangeReviewResult(ChangeReviewOutcome Outcome, DocumentUri? DocumentUri = null)
{
	/// <summary>Whether the action did what it was asked to do.</summary>
	public bool Succeeded => Outcome == ChangeReviewOutcome.Completed;
}
