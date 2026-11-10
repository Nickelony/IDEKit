using System.Diagnostics;
using System.Globalization;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>
/// Ends a child process and its descendants shortly after the host process is gone, on Linux and macOS, by starting a small watchdog shell
/// beside each bound child.
/// </summary>
/// <remarks>
/// <para>
/// The watchdog polls once a second. Once the host process is gone it stops the child, ends the descendants that <c>pgrep</c> reports,
/// and then kills the child, so a crashed host strands a child for about a second. The watchdog also ends when the child exits first. A host crash,
/// a kill signal and a normal exit of the host all end the child, because the guard cannot tell them apart.
/// </para>
/// <para>
/// The guarantee is weaker than the kill-on-close job object of Windows. The watchdog is a process of its own, so a bind costs one process start.
/// It identifies the host by process ID, so an ID that the operating system reuses within the poll interval defeats it. It ends the descendants
/// of the child only where <c>pgrep -P</c> exists, and only those that exist when the host is gone. A descendant that left the tree of the child
/// before then is not ended.
/// </para>
/// <para>
/// On Windows and on any other platform the guard reports <see cref="ChildProcessBindOutcome.NotGuarded"/>
/// and starts nothing. <see cref="PlatformChildProcessGuard.Instance"/> never selects this guard, so a host passes it where a guard is taken,
/// as the <c>ChildProcessLifetimeGuardFactory</c> of the language-server transport does.
/// </para>
/// </remarks>
public sealed class PosixChildProcessGuard : IChildProcessLifetimeGuard
{
	// The script closes the standard streams it inherited first, so the watchdog never holds a pipe of the host open. The arguments are the
	// process IDs of the host and the child. A stopped process cannot start new descendants while the tree is walked, and the check of the
	// child before the kill keeps a reused process ID from being hit when the child exited first.
	// The lines are joined with a line feed, because a raw string literal takes the line endings of the source file and a carriage return
	// would end up in the names the shell reads.
	internal static readonly string WatchdogScript = string.Join(
		'\n',
		"exec >/dev/null 2>&1 </dev/null",
		"host=$1",
		"child=$2",
		"end_tree() {",
		"  kill -STOP \"$1\"",
		"  for descendant in $(pgrep -P \"$1\"); do end_tree \"$descendant\"; done",
		"  kill -KILL \"$1\"",
		"}",
		"while kill -0 \"$host\" && kill -0 \"$child\"; do sleep 1; done",
		"kill -0 \"$host\" || { kill -0 \"$child\" && end_tree \"$child\"; }"
	);

	/// <summary>Starts a watchdog that ends <paramref name="process"/> and its descendants after the host process is gone.</summary>
	/// <param name="process">The child process to bind.</param>
	/// <returns>
	/// <see cref="ChildProcessBindResult.Bound"/> once the watchdog has started. <see cref="ChildProcessBindResult.NotGuarded"/> on a platform
	/// other than Linux and macOS. A failure to read the process ID of the child or to start the watchdog
	/// is in a result with <see cref="ChildProcessBindOutcome.Failed"/>, and the child is not guarded.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="process"/> is <see langword="null"/>.</exception>
	public ChildProcessBindResult Bind(Process process)
	{
		ArgumentNullException.ThrowIfNull(process);
		return Bind(process, Environment.ProcessId);
	}

	internal static ProcessStartInfo CreateWatchdogStartInfo(int hostProcessId, int childProcessId)
	{
		var startInfo = new ProcessStartInfo { FileName = "/bin/sh", UseShellExecute = false, CreateNoWindow = true };

		startInfo.ArgumentList.Add("-c");
		startInfo.ArgumentList.Add(WatchdogScript);
		startInfo.ArgumentList.Add("sh");
		startInfo.ArgumentList.Add(hostProcessId.ToString(CultureInfo.InvariantCulture));
		startInfo.ArgumentList.Add(childProcessId.ToString(CultureInfo.InvariantCulture));

		return startInfo;
	}

	// A test names another process as the host, so it can end that process and watch the child follow without ending the test host.
	internal static ChildProcessBindResult Bind(Process process, int hostProcessId)
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
			return ChildProcessBindResult.NotGuarded;

		try
		{
			if (process.HasExited)
				return Failed("The process has already exited.");

			int childProcessId = process.Id;

			using Process? watchdog = Process.Start(CreateWatchdogStartInfo(hostProcessId, childProcessId));

			return watchdog is null ? Failed("The watchdog process could not be started.") : ChildProcessBindResult.Bound;
		}
		catch (Exception exception)
		{
			return Failed("The process could not be bound to a watchdog.", exception);
		}
	}

	private static ChildProcessBindResult Failed(string reason, Exception? exception = null)
	{
		return new()
		{
			Outcome = ChildProcessBindOutcome.Failed,
			FailureReason = reason,
			Exception = exception,
		};
	}
}
