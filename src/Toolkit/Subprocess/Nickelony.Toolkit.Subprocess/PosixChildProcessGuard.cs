using System.Diagnostics;
using System.Globalization;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>
/// Ends a child process and its descendants shortly after the host process is gone, on Linux and macOS,
/// by starting a small watchdog shell beside each bound child.
/// </summary>
/// <remarks>
/// <para>
/// The watchdog polls once a second. Once the host process
/// is gone it stops the child, ends the descendants that <c>pgrep</c> reports, and then kills the child, so a crashed
/// host strands a child for about a second. The watchdog also ends when the child exits first. A crash of the host,
/// a signal that ends it and a normal exit of the host all end the child, because the guard cannot tell them apart.
/// The watchdog ignores the hang-up, interrupt, terminate and quit signals, so a signal sent to the process
/// group of the host or to its terminal ends the host and leaves the watchdog to end the child. A kill signal sent
/// to the whole group ends the watchdog with the host and the child.
/// </para>
/// <para>
/// The guarantee is weaker than the kill-on-close job object of Windows. The watchdog is a process
/// of its own, so a bind costs one process start. It identifies the host by process ID, so an ID that the operating
/// system reuses within the poll interval defeats it. It identifies the child by process ID and start time, so a child
/// that exits and whose ID another process reuses is not ended with the host; a reuse in the moment between the start
/// of the child and the first lookup of its start time is not detected. It ends the descendants of the child
/// only where <c>pgrep -P</c> exists, and only those that exist when the host is gone. A descendant that left the tree
/// of the child before then is not ended.
/// </para>
/// <para>
/// On Windows and on any other platform the guard reports <see cref="ChildProcessBindOutcome.NotGuarded"/>
/// and starts nothing. <see cref="PlatformChildProcessGuard.WithWatchdog"/> is the way to select this guard.
/// </para>
/// </remarks>
internal sealed class PosixChildProcessGuard : IChildProcessLifetimeGuard
{
	// Prints the start time of a process: the start time field of /proc/<pid>/stat, read after the last closing parenthesis because the name
	// of the process holds anything, or what ps prints where that file is absent. It prints nothing for a process that is gone.
	internal static readonly string StartTimeFunction = string.Join(
		'\n',
		"start_time() {",
		"  if [ -r \"/proc/$1/stat\" ]; then",
		"    read -r stat < \"/proc/$1/stat\" || return",
		"    set -- ${stat##*) }",
		"    shift 19",
		"    echo \"$1\"",
		"  else",
		"    ps -o lstart= -p \"$1\"",
		"  fi",
		"}"
	);

	// The script closes the standard streams it inherited first, so the watchdog never holds a pipe of the host open. It then ignores
	// the signals that a terminal or a process group sends, which the sleep inherits.

	// The arguments are the process IDs of the host and the child. The start time of the child is compared before every check and
	// before the tree is ended, so a process that reuses its ID is never ended.

	// A stopped process cannot start new descendants while the tree is walked. The lines are joined with a line feed, because a raw
	// string literal takes the line endings of the source file and a carriage return would end up in the names the shell reads.
	internal static readonly string WatchdogScript = BuildWatchdogScript(StartTimeFunction);

	/// <summary>The guard that every caller shares, which keeps no state of its own.</summary>
	internal static PosixChildProcessGuard Instance { get; } = new();

	private PosixChildProcessGuard() { }

	// The function that reads a start time is a parameter, so a test can make the time of a process change without waiting for the operating
	// system to reuse an ID.
	internal static string BuildWatchdogScript(string startTimeFunction)
	{
		return string.Join(
			'\n',
			"exec >/dev/null 2>&1 </dev/null",
			"trap '' HUP INT TERM QUIT",
			"host=$1",
			"child=$2",
			startTimeFunction,
			"child_start=$(start_time \"$child\")",
			"child_alive() {",
			"  kill -0 \"$child\" && [ \"$(start_time \"$child\")\" = \"$child_start\" ]",
			"}",
			"end_tree() {",
			"  kill -STOP \"$1\"",
			"  for descendant in $(pgrep -P \"$1\"); do end_tree \"$descendant\"; done",
			"  kill -KILL \"$1\"",
			"}",
			"while kill -0 \"$host\" && child_alive; do sleep 1; done",
			"kill -0 \"$host\" || { child_alive && end_tree \"$child\"; }"
		);
	}

	/// <summary>
	/// Starts a watchdog that ends <paramref name="process"/> and its descendants after the host process is gone.
	/// </summary>
	/// <param name="process">The child process to bind.</param>
	/// <returns>
	/// <see cref="ChildProcessBindResult.Bound"/> once the watchdog has started,
	/// and <see cref="ChildProcessBindResult.NotGuarded"/>
	/// on a platform other than Linux and macOS. A failure to read the child's process ID or to start the watchdog
	/// is in a result with <see cref="ChildProcessBindOutcome.Failed"/>, and the child stays unguarded.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="process"/> is <see langword="null"/>.</exception>
	public ChildProcessBindResult Bind(Process process)
	{
		ArgumentNullException.ThrowIfNull(process);
		return Bind(process, Environment.ProcessId);
	}

	internal static ProcessStartInfo CreateWatchdogStartInfo(int hostProcessId, int childProcessId, string? script = null)
	{
		var startInfo = new ProcessStartInfo
		{
			FileName = "/bin/sh",
			UseShellExecute = false,
			CreateNoWindow = true,
		};

		startInfo.ArgumentList.Add("-c");
		startInfo.ArgumentList.Add(script ?? WatchdogScript);
		startInfo.ArgumentList.Add("sh");
		startInfo.ArgumentList.Add(hostProcessId.ToString(CultureInfo.InvariantCulture));
		startInfo.ArgumentList.Add(childProcessId.ToString(CultureInfo.InvariantCulture));

		return startInfo;
	}

	// A test names another process as the host, so it can end that process and watch the child follow without ending the test host, and it
	// can name the script to run.
	internal static ChildProcessBindResult Bind(Process process, int hostProcessId, string? script = null)
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
			return ChildProcessBindResult.NotGuarded;

		try
		{
			if (process.HasExited)
				return Failed("The process has already exited.");

			int childProcessId = process.Id;

			using var watchdog = Process.Start(CreateWatchdogStartInfo(hostProcessId, childProcessId, script));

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
