using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>Contains how the start of a <see cref="ChangeReviewSession"/> ended.</summary>
/// <param name="Outcome">How the start ended.</param>
/// <param name="Session">
/// The review, for <see cref="ChangeReviewStartOutcome.Started"/>, which the caller disposes; otherwise,
/// <see langword="null"/>.
/// </param>
/// <param name="DocumentUri">
/// The document the start stopped at, or <see langword="null"/> when the review started.
/// </param>
public sealed record ChangeReviewStartResult(ChangeReviewStartOutcome Outcome, ChangeReviewSession? Session = null, DocumentUri? DocumentUri = null)
{
	/// <summary>Whether the review started.</summary>
	[MemberNotNullWhen(true, nameof(Session))]
	public bool Succeeded => Outcome == ChangeReviewStartOutcome.Started;
}
