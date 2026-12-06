using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Describes how attached views synchronized around a coordinator operation.</summary>
/// <remarks>
/// The enum can grow as the coordinator learns another way for the attached views to synchronize, so a host that
/// switches over it keeps a default branch.
/// </remarks>
public enum DocumentViewSynchronizationOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>No attached view needed synchronization, or every view operation succeeded.</summary>
	Synchronized = 1,

	/// <summary>One or more attached views prevented the operation before the document store was reached.</summary>
	Blocked = 2,

	/// <summary>
	/// The document operation completed, but one or more attached views remained unsynchronized afterward.
	/// </summary>
	Unsynchronized = 3,

	/// <summary>
	/// The caller canceled the token of <see cref="IDocumentViewCoordinator.PublishPendingEditsAsync"/>
	/// before the final check of the views, so no view state is reported.
	/// </summary>
	/// <remarks>
	/// The other operations report a cancellation through the outcome of their store result.
	/// </remarks>
	Canceled = 4,
}

/// <summary>Names why a view blocked a coordinator operation or remained unsynchronized after it.</summary>
/// <remarks>
/// The enum can grow as the coordinator learns another reason for a view to block an operation, so a host that switches
/// over it keeps a default branch.
/// </remarks>
public enum DocumentViewSynchronizationIssueKind
{
	/// <summary>No kind was recorded; the coordinator never reports it, and an issue rejects it.</summary>
	Unknown = 0,

	/// <summary>
	/// A call to the view failed or threw, the view failed an earlier synchronization, or its state probe threw.
	/// <see cref="DocumentViewSynchronizationIssue.Failure"/> carries the detail when the view reported one. A call
	/// that ended with an <see cref="OperationCanceledException"/> while its token was canceled, because the
	/// coordinator stopped, is of this kind too, and its failure has the code
	/// <see cref="Failures.DocumentOperationFailureCodes.Canceled"/> and keeps the exception.
	/// </summary>
	Failed = 1,

	/// <summary>The view holds edits it has not published to the document, and it reports no conflict.</summary>
	PendingEdits = 2,

	/// <summary>
	/// The view reports a conflict with the document, which it must resolve before an operation can replace the text.
	/// </summary>
	Conflict = 3,

	/// <summary>The view is attached to a document that a close would stop tracking.</summary>
	Attached = 4,
}

/// <summary>
/// Identifies a view that blocked a coordinator operation or remained unsynchronized after it, with the kind
/// of the issue and, when the view's synchronization failed, the failure it reported.
/// </summary>
/// <param name="ViewId">
/// The stable identifier of the view, or the marker <c>(unidentified view ...)</c> when a registered
/// view cannot report its id. The marker carries a per-instance discriminator so two such views stay distinct
/// in a normalized issue list.
/// </param>
/// <param name="Kind">
/// Why the view blocked the operation or remained unsynchronized. A conflict and pending edits take precedence
/// over a recorded failure, because the host resolves them first.
/// </param>
/// <param name="Failure">Explains the failed synchronization, when the view reported one.</param>
/// <exception cref="ArgumentNullException"><paramref name="ViewId"/> is <see langword="null"/>.</exception>
/// <exception cref="ArgumentOutOfRangeException">
/// <paramref name="Kind"/> is <see cref="DocumentViewSynchronizationIssueKind.Unknown"/> or not a defined value.
/// </exception>
/// <remarks>
/// <see cref="Failure"/> is <see langword="null"/> when the view blocked the operation through its state,
/// which <see cref="Kind"/> names and the host can inspect on the view itself. It is also <see langword="null"/>
/// when no detail exists, such as a failed member call that returned a failure outcome without one.
/// </remarks>
public sealed record DocumentViewSynchronizationIssue(
	string ViewId,
	DocumentViewSynchronizationIssueKind Kind,
	DocumentOperationFailure? Failure = null
)
{
	/// <summary>
	/// The stable identifier of the view, or the marker for a registered view that cannot report its id.
	/// </summary>
	/// <remarks>
	/// The value is never <see langword="null"/>.
	/// </remarks>
	public string ViewId { get; init; } = ViewId ?? throw new ArgumentNullException(nameof(ViewId));

	/// <summary>Why the view blocked the operation or remained unsynchronized.</summary>
	/// <remarks>
	/// The value is never <see cref="DocumentViewSynchronizationIssueKind.Unknown"/>.
	/// </remarks>
	public DocumentViewSynchronizationIssueKind Kind { get; init; } =
		Kind is DocumentViewSynchronizationIssueKind.Unknown || !Enum.IsDefined(Kind)
			? throw new ArgumentOutOfRangeException(nameof(Kind), Kind, "The kind must be a defined value other than Unknown.")
			: Kind;

	internal static DocumentViewSynchronizationIssue FailedView(string viewId, DocumentOperationFailure? failure = null) =>
		new(viewId, DocumentViewSynchronizationIssueKind.Failed, failure);
}

/// <summary>Contains the view-synchronization outcome of a coordinator operation.</summary>
/// <remarks>
/// <see cref="Issues"/> is de-duplicated by view id with an ordinal
/// comparison and sorted ordinally, so the reported order does not depend on registration or enumeration order.
/// When the same view is reported more than once, the entry whose <see cref="DocumentViewSynchronizationIssue.Kind"/>
/// takes precedence is kept, as the kind documents, and among entries of one kind
/// the one that carries a <see cref="DocumentViewSynchronizationIssue.Failure"/>. Only the factories create a value,
/// so every instance honors that.
/// </remarks>
public sealed record DocumentViewSynchronizationResult
{
	private DocumentViewSynchronizationResult(DocumentViewSynchronizationOutcome outcome, IReadOnlyList<DocumentViewSynchronizationIssue> issues)
	{
		Outcome = outcome;
		Issues = issues;
	}

	/// <summary>The synchronization outcome.</summary>
	public DocumentViewSynchronizationOutcome Outcome { get; }

	/// <summary>The views that blocked the operation or remained unsynchronized.</summary>
	/// <remarks>
	/// The list is empty when the outcome is <see cref="DocumentViewSynchronizationOutcome.Synchronized"/>
	/// or <see cref="DocumentViewSynchronizationOutcome.Canceled"/>. The value is never <see langword="null"/>.
	/// </remarks>
	public IReadOnlyList<DocumentViewSynchronizationIssue> Issues { get; }

	/// <summary>
	/// A synchronization outcome in which every attached view synchronized successfully, including when no view
	/// was attached.
	/// </summary>
	public static DocumentViewSynchronizationResult Synchronized { get; } = new(DocumentViewSynchronizationOutcome.Synchronized, []);

	/// <summary>
	/// A synchronization outcome of an operation whose caller canceled its token before the views were checked.
	/// </summary>
	public static DocumentViewSynchronizationResult Canceled { get; } = new(DocumentViewSynchronizationOutcome.Canceled, []);

	/// <summary>
	/// Creates the outcome of an operation that attached views blocked before the document store was reached.
	/// </summary>
	/// <param name="issues">
	/// The views that blocked the operation; a view listed more than once keeps the entry whose kind takes precedence.
	/// </param>
	/// <returns>The blocked outcome with the normalized issues.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="issues"/> is <see langword="null"/>.</exception>
	public static DocumentViewSynchronizationResult Blocked(IEnumerable<DocumentViewSynchronizationIssue> issues)
	{
		ArgumentNullException.ThrowIfNull(issues);
		return new(DocumentViewSynchronizationOutcome.Blocked, Normalize(issues));
	}

	/// <summary>
	/// Creates the outcome of a completed operation after which attached views remained unsynchronized.
	/// </summary>
	/// <param name="issues">
	/// The views that remained unsynchronized; a view listed more than once keeps the entry whose kind
	/// takes precedence.
	/// </param>
	/// <returns>The unsynchronized outcome with the normalized issues.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="issues"/> is <see langword="null"/>.</exception>
	public static DocumentViewSynchronizationResult Unsynchronized(IEnumerable<DocumentViewSynchronizationIssue> issues)
	{
		ArgumentNullException.ThrowIfNull(issues);
		return new(DocumentViewSynchronizationOutcome.Unsynchronized, Normalize(issues));
	}

	private static DocumentViewSynchronizationIssue[] Normalize(IEnumerable<DocumentViewSynchronizationIssue> issues)
	{
		return
		[
			.. issues
				.GroupBy(issue => issue.ViewId, StringComparer.Ordinal)
				.OrderBy(group => group.Key, StringComparer.Ordinal)
				.Select(group =>
					group.OrderByDescending(issue => GetPrecedence(issue.Kind)).ThenByDescending(issue => issue.Failure is not null).First()
				),
		];
	}

	// A conflict and pending edits come first because the host resolves them before anything else; a failed call follows, then the attached state.
	private static int GetPrecedence(DocumentViewSynchronizationIssueKind kind)
	{
		return kind switch
		{
			DocumentViewSynchronizationIssueKind.Conflict => 4,
			DocumentViewSynchronizationIssueKind.PendingEdits => 3,
			DocumentViewSynchronizationIssueKind.Failed => 2,
			DocumentViewSynchronizationIssueKind.Attached => 1,
			_ => 0,
		};
	}
}
