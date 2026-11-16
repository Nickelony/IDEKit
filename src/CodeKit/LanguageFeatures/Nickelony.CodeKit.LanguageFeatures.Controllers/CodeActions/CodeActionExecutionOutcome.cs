namespace Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;

/// <summary>
/// Classifies how <see cref="CodeActionController.ExecuteActionAsync"/> ended, so a presenter can tell the user
/// why nothing changed.
/// </summary>
public enum CodeActionExecutionOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The execute hook ran, and so did the action's command when it has one.</summary>
	Completed = 1,

	/// <summary>
	/// The editor's text differs from the text the action was requested for, or the action
	/// is not one of the published actions, so nothing ran.
	/// </summary>
	Stale = 2,

	/// <summary>The provider could not resolve the action into an edit or a command, so nothing ran.</summary>
	NotResolved = 3,

	/// <summary>The first execution of the same action was still running, so this call did nothing.</summary>
	AlreadyRunning = 4,

	/// <summary>The execute hook failed, so the command did not run.</summary>
	HookFailed = 5,

	/// <summary>The edit was applied, but the provider did not run the action's command or failed to.</summary>
	CommandFailed = 6,

	/// <summary>The controller was disposed before the action finished.</summary>
	Disposed = 7,
}
