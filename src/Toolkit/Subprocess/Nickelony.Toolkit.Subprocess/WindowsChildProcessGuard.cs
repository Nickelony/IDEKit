using System.Diagnostics;
using System.Runtime.Versioning;
using Nickelony.Toolkit.Subprocess.Windows;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>
/// Binds a child process to a <see cref="KillOnCloseJobObject"/>, so the operating system ends it when the job
/// is released.
/// </summary>
/// <remarks>
/// The shared <see cref="Instance"/> holds one job for every caller of the process
/// and nothing disposes it, so its handle lives until the process ends. A guard that a run or a test creates owns a job
/// of its own and releases it on <see cref="Dispose"/>.
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class WindowsChildProcessGuard : IChildProcessLifetimeGuard, IDisposable
{
	private readonly KillOnCloseJobObject _job = new();

	/// <summary>The guard that every caller of the process shares.</summary>
	internal static WindowsChildProcessGuard Instance { get; } = new();

	/// <summary>Releases the job handle, which terminates every process still assigned to it.</summary>
	public void Dispose() => _job.Dispose();

	/// <summary>Assigns the process to the kill-on-close job.</summary>
	/// <param name="process">The process to bind.</param>
	/// <returns>
	/// <see cref="ChildProcessBindResult.Bound"/> after the assignment. A failure is in the result
	/// of the call that met it: the call that could not create the job reports that, and every later call reports
	/// <see cref="ChildProcessBindResult.NotGuarded"/> without repeating it, as it does after the guard was disposed.
	/// </returns>
	public ChildProcessBindResult Bind(Process process)
	{
		if (_job.TryAssign(process, out JobObjectFailure? failure))
			return ChildProcessBindResult.Bound;

		return failure is null
			? ChildProcessBindResult.NotGuarded
			: new()
			{
				Outcome = ChildProcessBindOutcome.Failed,
				FailureReason = failure.FailureReason,
				Exception = failure.Exception,
			};
	}
}
