using System.Diagnostics;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>Provides the child-process lifetime guard of the current platform.</summary>
/// <remarks>
/// <para>
/// On Windows the child is assigned to a shared kill-on-close job object, so the operating
/// system terminates it when the host process exits or the last handle to the job is released. No other platform
/// exposes a comparable process-wide crash guard through this package, so there the guard is a documented no-op
/// that reports <see cref="ChildProcessBindOutcome.NotGuarded"/>, and a child relies on the owner's graceful shutdown
/// and on <see cref="Process.Kill(bool)"/>. A host on Linux or macOS that needs more takes <see cref="WithWatchdog"/>
/// where a guard is taken.
/// </para>
/// <para>
/// The guards are selected once, when this type is first used, and are process-wide state; every caller in the process
/// shares them.
/// </para>
/// </remarks>
public static class PlatformChildProcessGuard
{
	/// <summary>The guard of the current platform.</summary>
	public static IChildProcessLifetimeGuard Instance { get; } =
		OperatingSystem.IsWindows() ? WindowsChildProcessGuard.Instance : NoOpChildProcessLifetimeGuard.Instance;

	/// <summary>
	/// The guard of the current platform, which on Linux and macOS starts a watchdog beside each bound child.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The watchdog is a shell that polls once a second and, once the host process is gone, ends the child
	/// and its descendants, so a crashed host strands a child for about a second. A bind costs one process start.
	/// The watchdog identifies the host by process ID, so an ID that the operating system reuses within the poll
	/// interval defeats it, and it ends the descendants of the child only where <c>pgrep -P</c> exists.
	/// </para>
	/// <para>
	/// It is weaker than the kill-on-close job object that <see cref="Instance"/> uses on Windows,
	/// which is the guard here too. On another platform it reports <see cref="ChildProcessBindOutcome.NotGuarded"/>
	/// and starts nothing.
	/// </para>
	/// </remarks>
	public static IChildProcessLifetimeGuard WithWatchdog { get; } =
		OperatingSystem.IsWindows() ? WindowsChildProcessGuard.Instance : PosixChildProcessGuard.Instance;

	private sealed class NoOpChildProcessLifetimeGuard : IChildProcessLifetimeGuard
	{
		internal static NoOpChildProcessLifetimeGuard Instance { get; } = new();
		public ChildProcessBindResult Bind(Process process) => ChildProcessBindResult.NotGuarded;
	}
}
