namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>Describes how an action of a <see cref="ChangeReviewSession"/> ended.</summary>
public enum ChangeReviewOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The action did what it was asked to do.</summary>
	Completed = 1,

	/// <summary>
	/// A document differs from the text the review addressed, so the review diffed it again and the action did nothing. The person looks at the new
	/// hunks and asks again.
	/// </summary>
	Rebased = 2,

	/// <summary>A view of a document holds edits it cannot publish or a conflict, so the action did nothing.</summary>
	Blocked = 3,

	/// <summary>The hunk is not a pending hunk of the document, such as one that an earlier action settled.</summary>
	UnknownHunk = 4,

	/// <summary>The review holds no document with that URI.</summary>
	UnknownDocument = 5,

	/// <summary>A document is gone from the store, or the store refused the replacement.</summary>
	Failed = 6,

	/// <summary>The caller's token was canceled before the action changed the document.</summary>
	Canceled = 7,
}
