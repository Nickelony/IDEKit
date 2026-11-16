using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Views.Drafts;

/// <summary>Describes how the restore of a draft ended.</summary>
public enum DocumentDraftRestoreOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The document holds the text of the draft as an unsaved change.</summary>
	Restored = 1,

	/// <summary>The file differs from the file that the draft was typed over, so nothing changed.</summary>
	FileChanged = 2,

	/// <summary>The document holds unsaved changes already, so nothing changed.</summary>
	DocumentHasChanges = 3,

	/// <summary>The document already holds the text and format of the draft, so there is nothing to restore.</summary>
	AlreadySaved = 4,

	/// <summary>
	/// The store could not open the file, and <see cref="DocumentDraftRestoreResult.Failure"/> says why when it knows.
	/// </summary>
	OpenFailed = 5,

	/// <summary>The store or a view refused the replacement, so the document is as it was.</summary>
	ReplaceFailed = 6,

	/// <summary>The token was canceled, and the document is as it was.</summary>
	Canceled = 7,
}

/// <summary>Contains the outcome of restoring a draft.</summary>
/// <param name="Outcome">How the restore ended.</param>
/// <param name="Snapshot">
/// The document after a restore, or as the restore left it; <see langword="null"/> when the document
/// could not be opened or the restore was canceled before the document was known.
/// </param>
/// <param name="Failure">Explains an open that failed.</param>
public sealed record DocumentDraftRestoreResult(
	DocumentDraftRestoreOutcome Outcome,
	DocumentSnapshot? Snapshot,
	DocumentOperationFailure? Failure = null
);
