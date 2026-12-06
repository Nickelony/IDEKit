namespace Nickelony.CodeKit.Editor.AutoClosing;

/// <summary>Identifies the kind of auto-closing action to apply.</summary>
/// <remarks>
/// The enum can grow as the editor learns another auto-closing action, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum AutoClosingActionKind
{
	/// <summary>
	/// No action is applied; the default value and the failure result
	/// of <see cref="AutoClosingPlanner.TryPlanAction"/>.
	/// </summary>
	None = 0,

	/// <summary>The typed text and the closing text are inserted together, and the caret stays between them.</summary>
	InsertClosingText = 1,

	/// <summary>
	/// The caret moves past closing text that already follows it, so the closing text is not typed again.
	/// </summary>
	SkipExistingClosingText = 2,
}
