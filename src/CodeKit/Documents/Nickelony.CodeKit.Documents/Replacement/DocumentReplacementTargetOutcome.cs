namespace Nickelony.CodeKit.Documents.Replacement;

/// <summary>Identifies the state of one target after the replacements were applied.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum DocumentReplacementTargetOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>
	/// The replacement was not applied: the target was either not attempted (an earlier failure
	/// stopped the application, or the application was canceled) or rejected without the document being mutated.
	/// </summary>
	NotApplied = 1,

	/// <summary>The target applied successfully or was a confirmed no-op.</summary>
	Applied = 2,

	/// <summary>The target's final state could not be read or determined.</summary>
	StateUnknown = 3,
}
