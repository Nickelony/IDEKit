using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Views;

/// <summary>Contains the outcome of refreshing a view from document content.</summary>
/// <param name="Outcome">The refresh outcome.</param>
/// <param name="Failure">Explains a failed refresh, when one occurred.</param>
/// <remarks>
/// Any outcome other than <see cref="DocumentViewRefreshOutcome.Refreshed"/> requires the coordinator to treat the view as unsynchronized
/// until it is refreshed successfully.
/// </remarks>
public sealed record DocumentViewRefreshResult(DocumentViewRefreshOutcome Outcome, DocumentOperationFailure? Failure = null);

/// <summary>Describes the outcome of refreshing a view.</summary>
public enum DocumentViewRefreshOutcome
{
	Refreshed,

	/// <summary>The view could not apply the snapshot immediately: it keeps its current content and is marked stale.</summary>
	MarkedStale,

	/// <summary>The view could not apply the document content.</summary>
	Failed,
}
