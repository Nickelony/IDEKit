using System.Diagnostics;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>Provides the child-process lifetime guard of the current platform.</summary>
/// <remarks>
/// <para>
/// On Windows the child is assigned to a shared kill-on-close job object, so the operating system terminates it when the host
/// process exits or the last handle to the job is released. No other platform exposes a comparable process-wide crash guard through this package,
/// so there the guard is a documented no-op that reports <see cref="ChildProcessBindOutcome.NotGuarded"/>, and a child relies on the owner's
/// graceful shutdown and on <see cref="Process.Kill(bool)"/>. A host on Linux or macOS that needs more passes a <see cref="PosixChildProcessGuard"/>
/// where a guard is taken.
/// </para>
/// <para>
/// The guard is selected once, when this type is first used, and is process-wide state; every caller in the process shares it.
/// </para>
/// </remarks>
public static class PlatformChildProcessGuard
{
	/// <summary>The guard of the current platform.</summary>
	public static IChildProcessLifetimeGuard Instance { get; } =
		OperatingSystem.IsWindows() ? WindowsChildProcessGuard.Instance : NoOpChildProcessLifetimeGuard.Instance;

	private sealed class NoOpChildProcessLifetimeGuard : IChildProcessLifetimeGuard
	{
		internal static NoOpChildProcessLifetimeGuard Instance { get; } = new();
		public ChildProcessBindResult Bind(Process process) => ChildProcessBindResult.NotGuarded;
	}
}
