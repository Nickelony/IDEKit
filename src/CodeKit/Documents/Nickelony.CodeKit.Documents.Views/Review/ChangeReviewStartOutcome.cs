namespace Nickelony.CodeKit.Documents.Views.Review;

/// <summary>Describes how the start of a <see cref="ChangeReviewSession"/> ended.</summary>
/// <remarks>
/// The enum can grow as the start learns to tell another reason apart, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum ChangeReviewStartOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The review started, and the result holds it.</summary>
	Started = 1,

	/// <summary>The store tracks no document with that URI, as one that closed since the host chose it.</summary>
	DocumentNotTracked = 2,

	/// <summary>No view shows the document, so a hunk would land where nobody sees it.</summary>
	NoView = 3,

	/// <summary>A view of the document holds edits it cannot publish, or a conflict.</summary>
	Blocked = 4,

	/// <summary>The caller's token was canceled before the review started.</summary>
	Canceled = 5,
}
