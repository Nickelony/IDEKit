using Nickelony.CodeKit.Documents;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>Contains how an action of a <see cref="ChangeReviewSession"/> ended.</summary>
/// <param name="Outcome">How the action ended.</param>
/// <param name="DocumentUri">The document the action stopped at, or <see langword="null"/> when it completed.</param>
public sealed record ChangeReviewResult(ChangeReviewOutcome Outcome, DocumentUri? DocumentUri = null)
{
	/// <summary>Whether the action did what it was asked to do.</summary>
	public bool Succeeded => Outcome == ChangeReviewOutcome.Completed;

	/// <summary>
	/// What the document store answered when it did not replace the document of a
	/// <see cref="ChangeReviewOutcome.Failed"/> action; otherwise, <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// <see cref="DocumentMutationOutcome.OperationInProgress"/> says a file operation held the document,
	/// which is transient, so the host asks again once the operation ends. Any other answer is a refusal.
	/// A <see cref="ChangeReviewOutcome.Failed"/> result that never reached the store, such as one for a document
	/// that kept taking another URI while the review followed it, has no store outcome.
	/// </remarks>
	public DocumentMutationOutcome? StoreOutcome { get; init; }
}
