using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Views;

/// <summary>Contains the outcome of refreshing a view from document content.</summary>
/// <param name="Outcome">The refresh outcome.</param>
/// <param name="Failure">Explains a failed refresh, when one occurred.</param>
/// <remarks>
/// Any outcome other than <see cref="DocumentViewRefreshOutcome.Refreshed"/> requires the coordinator to treat the view
/// as unsynchronized until it is refreshed successfully.
/// </remarks>
public sealed record DocumentViewRefreshResult(DocumentViewRefreshOutcome Outcome, DocumentOperationFailure? Failure = null);

/// <summary>Describes the outcome of refreshing a view.</summary>
/// <remarks>
/// The enum can grow as a refresh learns another way to end, so a host that switches over it keeps a default branch.
/// </remarks>
public enum DocumentViewRefreshOutcome
{
	/// <summary>No outcome was recorded; a view never returns it, and the coordinator treats it as a failure.</summary>
	Unknown = 0,

	/// <summary>
	/// The view holds the document content: it applied the snapshot, or it already held a newer one and ignored
	/// this one.
	/// </summary>
	Refreshed = 1,

	/// <summary>
	/// The view could not apply the snapshot immediately: it keeps its current content and is marked stale.
	/// </summary>
	MarkedStale = 2,

	/// <summary>The view could not apply the document content.</summary>
	Failed = 3,
}
