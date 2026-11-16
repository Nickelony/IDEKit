namespace Nickelony.Toolkit.Subprocess.Windows;

/// <summary>
/// Describes why <see cref="KillOnCloseJobObject.TryAssign"/> could not create the job or assign a process to it.
/// </summary>
public sealed record JobObjectFailure
{
	/// <summary>
	/// The sentence that says which step failed, with the Win32 error code where the operating system gave one.
	/// </summary>
	public required string FailureReason { get; init; }

	/// <summary>
	/// The exception that ended the attempt, or <see langword="null"/> when the failure came from a Win32 error code.
	/// </summary>
	public Exception? Exception { get; init; }
}
