using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Replacement;

/// <summary>Identifies the outcome of applying prepared whole-content replacements to several documents.</summary>
/// <remarks>
/// <see cref="ValidationFailed"/> comes from the host's edit-preparation layer before any mutation,
/// together with the preparation issues; the library's <see cref="DocumentReplacementApplier"/> produces
/// only the remaining outcomes.
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum DocumentReplacementOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>
	/// Target resolution or edit preparation failed before mutation; the host populates
	/// <see cref="DocumentReplacementResult.Issues"/> for this outcome.
	/// </summary>
	ValidationFailed = 1,

	/// <summary>Every prepared target applied successfully or was a no-op.</summary>
	Applied = 2,

	/// <summary>
	/// The application was canceled before any target changed a document; a target already satisfied as a no-op
	/// may still be listed as applied.
	/// </summary>
	Canceled = 3,

	/// <summary>
	/// A runtime target failure occurred after preflight, or the application was canceled after a confirmed change,
	/// so not all targets were applied or confirmed.
	/// </summary>
	PartiallyApplied = 4,
}

/// <summary>Describes the outcome of applying prepared whole-content replacements to several documents.</summary>
/// <remarks>
/// The changed and unknown document URIs are de-duplicated with the identity policy of the options
/// supplied to the factory, preserving first-occurrence order; supply the options that the store uses so the comparison
/// cannot drift from document identity. The static factories produce well-formed outcomes, so the outcome, failure,
/// and changes members cannot contradict each other.
/// </remarks>
public sealed class DocumentReplacementResult
{
	private DocumentReplacementResult(
		DocumentReplacementOutcome outcome,
		IReadOnlyList<DocumentReplacementTargetResult> targetResults,
		IReadOnlyList<DocumentUri> unknownDocumentUris,
		IReadOnlyList<TextEditPreparationIssue> issues,
		DocumentOperationFailure? failure,
		IReadOnlyList<DocumentReplacementChange> changes,
		DocumentStoreOptions? options = null
	)
	{
		DocumentUriComparer comparer = (options ?? DocumentStoreOptions.Default).IdentityPolicy.Comparer;

		Outcome = outcome;
		TargetResults = Array.AsReadOnly([.. targetResults]);
		PreparedOperationCount = CountPreparedOperations(TargetResults);
		Changes = Array.AsReadOnly([.. changes]);
		ChangedDocumentUris = Array.AsReadOnly([.. Changes.Select(change => change.DocumentUri).Distinct(comparer)]);
		UnknownDocumentUris = Array.AsReadOnly([.. unknownDocumentUris.Distinct(comparer)]);
		Issues = Array.AsReadOnly([.. issues]);
		Failure = failure;
	}

	// The result's prepared-operation count is the number of per-target results that hold one, which every
	// construction path populates in application order, so the total cannot drift from its parts.
	private static int CountPreparedOperations(IReadOnlyList<DocumentReplacementTargetResult> targetResults)
	{
		int total = 0;

		for (int index = 0; index < targetResults.Count; index++)
		{
			if (targetResults[index].HasPreparedOperation)
				total++;
		}

		return total;
	}

	/// <summary>Creates the result of an application whose every prepared target applied or was a no-op.</summary>
	/// <param name="targetResults">The per-target outcomes in application order.</param>
	/// <param name="changes">The before-and-after content captured for confirmed target transformations.</param>
	/// <param name="options">
	/// The options whose identity policy de-duplicates <see cref="ChangedDocumentUris"/>;
	/// the default follows the operating system. Supply the options that the store uses so the comparison cannot drift
	/// from document identity.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="targetResults"/> or <paramref name="changes"/> is <see langword="null"/>.
	/// </exception>
	public static DocumentReplacementResult Applied(
		IReadOnlyList<DocumentReplacementTargetResult> targetResults,
		IReadOnlyList<DocumentReplacementChange> changes,
		DocumentStoreOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(targetResults);
		ArgumentNullException.ThrowIfNull(changes);

		return new(
			outcome: DocumentReplacementOutcome.Applied,
			targetResults,
			unknownDocumentUris: [],
			issues: [],
			failure: null,
			changes,
			options
		);
	}

	/// <summary>
	/// Creates the result of an application that a target failure stopped, or that was canceled
	/// after a confirmed change.
	/// </summary>
	/// <param name="targetResults">The per-target outcomes in application order.</param>
	/// <param name="changes">The before-and-after content captured for confirmed target transformations.</param>
	/// <param name="unknownDocumentUris">The targets whose final content could not be confirmed.</param>
	/// <param name="failure">The failure detail that stopped the application.</param>
	/// <param name="options">
	/// The options
	/// whose identity policy de-duplicates <see cref="ChangedDocumentUris"/> and <see cref="UnknownDocumentUris"/>;
	/// the default follows the operating system. Supply the options that the store uses so the comparison cannot drift
	/// from document identity.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="targetResults"/>, <paramref name="changes"/>, <paramref name="unknownDocumentUris"/>
	/// or <paramref name="failure"/> is <see langword="null"/>.
	/// </exception>
	public static DocumentReplacementResult PartiallyApplied(
		IReadOnlyList<DocumentReplacementTargetResult> targetResults,
		IReadOnlyList<DocumentReplacementChange> changes,
		IReadOnlyList<DocumentUri> unknownDocumentUris,
		DocumentOperationFailure failure,
		DocumentStoreOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(targetResults);
		ArgumentNullException.ThrowIfNull(changes);
		ArgumentNullException.ThrowIfNull(unknownDocumentUris);
		ArgumentNullException.ThrowIfNull(failure);

		return new(outcome: DocumentReplacementOutcome.PartiallyApplied, targetResults, unknownDocumentUris, issues: [], failure, changes, options);
	}

	/// <summary>Creates the result of an application that was canceled before any target changed a document.</summary>
	/// <param name="targetResults">The per-target outcomes in application order.</param>
	/// <param name="failure">The optional failure detail that describes the cancellation.</param>
	/// <param name="options">
	/// The options whose identity policy is used for the document URI lists; the default follows the operating system.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="targetResults"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The changes and the document URI lists are always empty for this outcome.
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
			unknownDocumentUris: [],
			issues: [],
			failure,
			changes: [],
			options
		);
	}

	/// <summary>Creates the result of an application that failed validation before any document was mutated.</summary>
	/// <param name="issues">The edit-preparation issues that describe the validation failure.</param>
	/// <param name="failure">The optional failure detail.</param>
	/// <param name="options">
	/// The options whose identity policy is used for the document URI lists; the default follows the operating system.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="issues"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The changes and the document URI lists are always empty for this outcome.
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
			unknownDocumentUris: [],
			issues,
			failure,
			changes: [],
			options
		);
	}

	/// <summary>How the replacement ended, as the factory that built the result classified it.</summary>
	public DocumentReplacementOutcome Outcome { get; }

	/// <summary>
	/// The number of targets that have a prepared replacement operation: those of <see cref="TargetResults"/> whose
	/// <see cref="DocumentReplacementTargetResult.HasPreparedOperation"/> is <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// A prepared operation is not necessarily an applied one: an operation rejected before it changed content
	/// still counts here, while <see cref="ChangedDocumentUris"/> lists only the targets whose change was confirmed.
	/// </remarks>
	public int PreparedOperationCount { get; }

	/// <summary>The per-target outcomes in application order.</summary>
	public IReadOnlyList<DocumentReplacementTargetResult> TargetResults { get; }

	/// <summary>The URIs of the documents for which a content change was confirmed.</summary>
	/// <remarks>
	/// A target the document store accepted as <see cref="DocumentMutationOutcome.Unchanged"/> is not listed,
	/// because the applier did not transform the document. The URIs are derived from <see cref="Changes"/>
	/// and de-duplicated with the configured identity policy.
	/// </remarks>
	public IReadOnlyList<DocumentUri> ChangedDocumentUris { get; }

	/// <summary>The URIs of the documents whose final content could not be confirmed.</summary>
	public IReadOnlyList<DocumentUri> UnknownDocumentUris { get; }

	/// <summary>
	/// The edit-preparation issues produced with <see cref="DocumentReplacementOutcome.ValidationFailed"/>.
	/// </summary>
	public IReadOnlyList<TextEditPreparationIssue> Issues { get; }

	/// <summary>The failure detail for a failed or canceled application, when a detail is available.</summary>
	public DocumentOperationFailure? Failure { get; }

	/// <summary>The non-atomic before-and-after changes for confirmed target transformations.</summary>
	/// <remarks>
	/// The factories copy the list they are given, so a later change of the caller's list cannot leak into the result.
	/// The changes are captured after the fact and provide no rollback or all-target atomicity; persisting or rolling
	/// back the recorded changes is the host's responsibility.
	/// </remarks>
	public IReadOnlyList<DocumentReplacementChange> Changes { get; }
}
