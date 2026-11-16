namespace Nickelony.Toolkit.Tasks;

/// <summary>Classifies how the run of a task ended.</summary>
/// <remarks>
/// The set can grow, so a host that switches over it keeps a default branch.
/// </remarks>
public enum TaskRunOutcome
{
	/// <summary>No run produces this value, so a result built without an outcome never reads as a success.</summary>
	Unknown = 0,

	/// <summary>The tool exited; <see cref="TaskRunResult.ExitCode"/> holds its exit code.</summary>
	Exited = 1,

	/// <summary>The token of the run was canceled, before the tool started or while it ran.</summary>
	Canceled = 2,

	/// <summary>The operating system refused to start the tool, or the expanded command is blank.</summary>
	StartFailed = 3,

	/// <summary>
	/// A variable of the task is undefined, so nothing was started;
	/// <see cref="TaskRunResult.UnresolvedVariables"/> names them.
	/// </summary>
	UnresolvedVariables = 4,
}
