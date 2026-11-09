using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Documents.Replacement;

/// <summary>Identifies the outcome of multi-file workspace-edit application.</summary>
/// <remarks>
/// <see cref="ValidationFailed"/> comes from the host's edit-preparation layer before any mutation, together with the preparation issues;
/// the library's <see cref="DocumentReplacementApplier"/> produces only the remaining outcomes.
/// </remarks>
public enum DocumentReplacementOutcome
{
	/// <summary>No outcome was recorded; a default-constructed result does not describe a completed operation.</summary>
	Unknown = 0,

	/// <summary>
	/// Target resolution or edit preparation failed before mutation; the host populates <see cref="DocumentReplacementResult.Issues"/>
	/// for this outcome.
	/// </summary>
	ValidationFailed = 1,

	/// <summary>Every prepared target applied successfully or was a no-op.</summary>
	Completed = 2,

	/// <summary>
	/// The application was canceled before any target changed a document; a target already satisfied as a no-op may still be listed as applied.
	/// </summary>
	Canceled = 3,

	/// <summary>
	/// A runtime target failure occurred after preflight, or the application was canceled after a confirmed change, so not all targets were applied
	/// or confirmed.
	/// </summary>
	PartiallyApplied = 4,
}

/// <summary>Describes the outcome of applying prepared whole-content replacements to several documents.</summary>
/// <remarks>
/// The changed and unknown document ids are de-duplicated with the path comparison of the options supplied
/// to the factory, preserving first-occurrence order; supply the options that the store uses so the comparison cannot drift from document identity.
/// The static factories produce well-formed outcomes, so the outcome, failure, and changes members cannot contradict each other.
/// </remarks>
public sealed class DocumentReplacementResult
{
	private DocumentReplacementResult(
		DocumentReplacementOutcome outcome,
		IReadOnlyList<DocumentReplacementTargetResult> targetResults,
		IReadOnlyList<string> unknownDocumentIds,
		IReadOnlyList<TextEditPreparationIssue> issues,
		DocumentOperationFailure? failure,
		DocumentReplacementChanges changes,
		DocumentStoreOptions? options = null
	)
	{
		StringComparer comparer = (options ?? DocumentStoreOptions.Default).PathComparison.Comparer;

		Outcome = outcome;
		TargetResults = Array.AsReadOnly([.. targetResults]);
		PreparedOperationCount = SumPreparedOperationCounts(TargetResults);
		ChangedDocumentIds = Array.AsReadOnly([.. changes.DocumentChanges.Select(change => change.DocumentId).Distinct(comparer)]);
		UnknownDocumentIds = Array.AsReadOnly([.. unknownDocumentIds.Distinct(comparer)]);
		Issues = Array.AsReadOnly([.. issues]);
		Failure = failure;
		Changes = changes;
	}

	// The result's prepared-operation count is the sum over the per-target results, which every
	// construction path populates in application order, so the total cannot drift from its parts.
	private static int SumPreparedOperationCounts(IReadOnlyList<DocumentReplacementTargetResult> targetResults)
	{
		int total = 0;

		for (int index = 0; index < targetResults.Count; index++)
			total += targetResults[index].PreparedOperationCount;

		return total;
	}

	/// <param name="targetResults">The per-target outcomes in application order.</param>
	/// <param name="changes">The before-and-after content captured for confirmed target transformations.</param>
	/// <param name="options">
	/// The options whose path comparison de-duplicates <see cref="ChangedDocumentIds"/>; the default follows the operating system. Supply the options
	/// that the store uses so the comparison cannot drift from document identity.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="targetResults"/> or <paramref name="changes"/> is <see langword="null"/>.</exception>
	public static DocumentReplacementResult Completed(
		IReadOnlyList<DocumentReplacementTargetResult> targetResults,
		DocumentReplacementChanges changes,
		DocumentStoreOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(targetResults);
		ArgumentNullException.ThrowIfNull(changes);

		return new(outcome: DocumentReplacementOutcome.Completed, targetResults, unknownDocumentIds: [], issues: [], failure: null, changes, options);
	}

	/// <param name="targetResults">The per-target outcomes in application order.</param>
	/// <param name="unknownDocumentIds">The targets whose final content could not be confirmed.</param>
	/// <param name="failure">The failure detail that stopped the application.</param>
	/// <param name="changes">The before-and-after content captured for confirmed target transformations.</param>
	/// <param name="options">
	/// The options whose path comparison de-duplicates <see cref="ChangedDocumentIds"/> and <see cref="UnknownDocumentIds"/>; the default follows
	/// the operating system. Supply the options that the store uses so the comparison cannot drift from document identity.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="targetResults"/>, <paramref name="unknownDocumentIds"/>, <paramref name="failure"/>,
	/// or <paramref name="changes"/> is <see langword="null"/>.
	/// </exception>
	public static DocumentReplacementResult PartiallyApplied(
		IReadOnlyList<DocumentReplacementTargetResult> targetResults,
		IReadOnlyList<string> unknownDocumentIds,
		DocumentOperationFailure failure,
		DocumentReplacementChanges changes,
		DocumentStoreOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(targetResults);
		ArgumentNullException.ThrowIfNull(unknownDocumentIds);
		ArgumentNullException.ThrowIfNull(failure);
		ArgumentNullException.ThrowIfNull(changes);

		return new(outcome: DocumentReplacementOutcome.PartiallyApplied, targetResults, unknownDocumentIds, issues: [], failure, changes, options);
	}

	/// <param name="targetResults">The per-target outcomes in application order.</param>
	/// <param name="failure">The optional failure detail that describes the cancellation.</param>
	/// <param name="options">The options whose path comparison is used for the document id lists; the default follows the operating system.</param>
	/// <exception cref="ArgumentNullException"><paramref name="targetResults"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The changes and the document id lists are always empty for this outcome.
	/// </remarks>
	public static DocumentReplacementResult Canceled(
		IReadOnlyList<DocumentReplacementTargetResult> targetResults,
		DocumentOperationFailure? failure = null,
		DocumentStoreOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(targetResults);

		return new(
			outcome: DocumentReplacementOutcome.Canceled,
			targetResults,
			unknownDocumentIds: [],
			issues: [],
			failure,
			changes: new DocumentReplacementChanges([]),
			options
		);
	}

	/// <param name="issues">The edit-preparation issues that describe the validation failure.</param>
	/// <param name="failure">The optional failure detail.</param>
	/// <param name="options">The options whose path comparison is used for the document id lists; the default follows the operating system.</param>
	/// <exception cref="ArgumentNullException"><paramref name="issues"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The changes and the document id lists are always empty for this outcome.
	/// </remarks>
	public static DocumentReplacementResult ValidationFailed(
		IReadOnlyList<TextEditPreparationIssue> issues,
		DocumentOperationFailure? failure = null,
		DocumentStoreOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(issues);

		return new(
			outcome: DocumentReplacementOutcome.ValidationFailed,
			targetResults: [],
			unknownDocumentIds: [],
			issues,
			failure,
			changes: new DocumentReplacementChanges([]),
			options
		);
	}

	public DocumentReplacementOutcome Outcome { get; }

	/// <summary>
	/// The total number of prepared replacement operations across all targets:
	/// the sum of <see cref="DocumentReplacementTargetResult.PreparedOperationCount"/> over <see cref="TargetResults"/>.
	/// </summary>
	/// <remarks>
	/// A prepared operation is not necessarily an applied one: an operation rejected before it changed content
	/// still counts here, while <see cref="ChangedDocumentIds"/> lists only the targets whose change was confirmed.
	/// </remarks>
	public int PreparedOperationCount { get; }

	/// <summary>The per-target outcomes in application order.</summary>
	public IReadOnlyList<DocumentReplacementTargetResult> TargetResults { get; }

	/// <summary>The document ids for which a content change was confirmed.</summary>
	/// <remarks>
	/// A target the document store accepted as <see cref="DocumentMutationOutcome.NoChange"/> is not listed, because the applier
	/// did not transform the document. The ids are derived from <see cref="Changes"/> and de-duplicated with the configured comparison.
	/// </remarks>
	public IReadOnlyList<string> ChangedDocumentIds { get; }

	/// <summary>The document ids whose final content could not be confirmed.</summary>
	public IReadOnlyList<string> UnknownDocumentIds { get; }

	/// <summary>The edit-preparation issues produced with <see cref="DocumentReplacementOutcome.ValidationFailed"/>.</summary>
	public IReadOnlyList<TextEditPreparationIssue> Issues { get; }

	/// <summary>The failure detail for a failed or canceled application, when a detail is available.</summary>
	public DocumentOperationFailure? Failure { get; }

	/// <summary>The non-atomic before-and-after changes for confirmed target transformations.</summary>
	public DocumentReplacementChanges Changes { get; }
}
