using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Drafts;

/// <summary>Describes how a write or a delete of a draft ended.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum DocumentDraftOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The draft file holds the complete text.</summary>
	Written = 1,

	/// <summary>No draft file remains for the document, whether or not one existed.</summary>
	Deleted = 2,

	/// <summary>The token was canceled before the operation changed the draft file, so the file is as it was.</summary>
	Canceled = 3,

	/// <summary>The operation failed, and <see cref="DocumentDraftResult.Failure"/> says why.</summary>
	Failed = 4,
}

/// <summary>Contains the outcome of writing or deleting a draft.</summary>
/// <param name="Outcome">How the operation ended.</param>
/// <param name="Failure">
/// Explains a failed operation, with the <see cref="DocumentOperationFailureCodes.WriteFailed"/> code
/// or <see cref="DocumentOperationFailureCodes.DeleteFailed"/>.
/// </param>
public sealed record DocumentDraftResult(DocumentDraftOutcome Outcome, DocumentOperationFailure? Failure = null);
