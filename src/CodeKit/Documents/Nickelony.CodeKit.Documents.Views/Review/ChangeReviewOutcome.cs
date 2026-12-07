namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>Describes how an action of a <see cref="ChangeReviewSession"/> ended.</summary>
/// <remarks>
/// The enum can grow as a review session learns another way for an action to end, so a host that switches over it keeps
/// a default branch.
/// </remarks>
public enum ChangeReviewOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The action did what it was asked to do.</summary>
	Completed = 1,

	/// <summary>
	/// A document differs from the text the review addressed, so the review diffed it again and the action did nothing.
	/// </summary>
	/// <remarks>
	/// The user looks at the new hunks and asks again.
	/// </remarks>
	Rebased = 2,

	/// <summary>A view of a document holds edits it cannot publish or a conflict, so the action did nothing.</summary>
	Blocked = 3,

	/// <summary>The hunk is not a pending hunk of the document, such as one that an earlier action settled.</summary>
	HunkNotFound = 4,

	/// <summary>The review holds no document with that URI.</summary>
	DocumentNotFound = 5,

	/// <summary>The store did not replace the document: it refused the text or was busy with the document.</summary>
	/// <remarks>
	/// <see cref="ChangeReviewResult.StoreOutcome"/> tells a busy store (a file operation holds the document,
	/// which is transient) from a refusal. A failure that never reached the store, such as a document that kept taking
	/// another URI while the review followed it, has no store outcome. A document whose views could not publish ends
	/// the action as <see cref="Blocked"/> instead.
	/// </remarks>
	Failed = 6,

	/// <summary>The caller's token was canceled before the action changed the document.</summary>
	Canceled = 7,

	/// <summary>A document of the review is closed, so its review ended and the action skipped it.</summary>
	/// <remarks>
	/// The result names the document, and <see cref="ChangeReviewSession.Documents"/> does not list it.
	/// </remarks>
	DocumentClosed = 8,
}
