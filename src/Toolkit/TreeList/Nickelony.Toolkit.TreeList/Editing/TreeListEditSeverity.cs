namespace Nickelony.Toolkit.TreeList;

/// <summary>How serious a problem with the typed name is.</summary>
/// <remarks>
/// The set is closed because a problem either stops the commit of the name or only tells the user, so a
/// <see langword="switch"/> over it needs no default branch.
/// </remarks>
public enum TreeListEditSeverity
{
	/// <summary>The name cannot be committed.</summary>
	Error = 0,

	/// <summary>The name can be committed, and the user sees the message.</summary>
	Warning = 1,
}
