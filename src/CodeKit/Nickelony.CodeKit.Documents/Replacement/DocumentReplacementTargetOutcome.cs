namespace Nickelony.CodeKit.Documents.Replacement;

/// <summary>Identifies one target's runtime state after workspace-edit application.</summary>
public enum DocumentReplacementTargetOutcome
{
	/// <summary>The target's final state could not be read or determined, or no state was recorded.</summary>
	Unknown = 0,

	/// <summary>
	/// The replacement was not applied: the target was either not attempted (an earlier failure stopped the application,
	/// or the application was canceled) or rejected without the document being mutated.
	/// </summary>
	NotApplied = 1,

	/// <summary>The target applied successfully or was a confirmed no-op.</summary>
	Applied = 2,
}
