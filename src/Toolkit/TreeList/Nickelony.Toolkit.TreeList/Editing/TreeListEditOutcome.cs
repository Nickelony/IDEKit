namespace Nickelony.Toolkit.TreeList;

/// <summary>How a commit of the inline box ended.</summary>
/// <remarks>
/// The set can grow after 1.0, so a switch over it keeps a default branch.
/// </remarks>
public enum TreeListEditOutcome
{
	/// <summary>No commit ended; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The host applied the name.</summary>
	Committed = 1,

	/// <summary>The host refused the name, and the box stays open with the issue.</summary>
	Rejected = 2,

	/// <summary>The host failed to apply the name, and the box stays open with the issue.</summary>
	Failed = 3,

	/// <summary>The caller canceled the commit with its token.</summary>
	Canceled = 4,

	/// <summary>
	/// The box closed with nothing to apply: a rename to the same name, or a blank name for a new item.
	/// </summary>
	/// <remarks>
	/// A rename to a blank name is validated and committed like any other name, so the policy decides it.
	/// </remarks>
	Unchanged = 5,

	/// <summary>No edit was open, or a commit was already running; nothing changed.</summary>
	Ignored = 6,
}
