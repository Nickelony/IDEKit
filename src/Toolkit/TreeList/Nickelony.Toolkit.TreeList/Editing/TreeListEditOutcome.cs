namespace Nickelony.Toolkit.TreeList;

/// <summary>How a commit of the inline box ended.</summary>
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

	/// <summary>The commit was canceled by the owner.</summary>
	Canceled = 4,
}
