namespace Nickelony.Toolkit.Modal;

/// <summary>How a modal ended.</summary>
/// <remarks>
/// The enum can grow as the package learns another way for a modal to end, so a host that switches over it keeps a
/// default branch.
/// </remarks>
public enum ModalOutcome
{
	/// <summary>The modal has not ended, so it has no outcome yet.</summary>
	Unknown = 0,

	/// <summary>The content of the modal answered, so the result is the one it gave.</summary>
	Completed = 1,

	/// <summary>
	/// The modal closed before the content answered, such as a window closed with its close button, so the result is
	/// the dismissed result of the session.
	/// </summary>
	Dismissed = 2,
}
