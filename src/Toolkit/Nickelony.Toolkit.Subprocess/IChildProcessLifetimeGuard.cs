using System.Diagnostics;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>
/// Binds a freshly started child process to a platform-specific lifetime mechanism so a host crash or an abrupt teardown cannot strand it.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PlatformChildProcessGuard.Instance"/> is the guard of the current platform: on Windows the child joins a shared
/// kill-on-close job object, and every other platform uses a no-op because no comparable process-wide crash guard exists through this package.
/// A host that owns a container or job of its own implements this interface instead.
/// </para>
/// <para>
/// A guard never throws: it reports a failure to bind through the <see cref="ChildProcessBindResult"/> so the caller can continue
/// and log it. A caller invokes a guard on its startup path, so a bind must be cheap and must not block.
/// </para>
/// </remarks>
public interface IChildProcessLifetimeGuard
{
	/// <summary>Tries to bind <paramref name="process"/> to the guard's lifetime mechanism.</summary>
	/// <param name="process">The child process to bind.</param>
	/// <returns>How the attempt ended; a failure is in the result and is never thrown.</returns>
	ChildProcessBindResult Bind(Process process);
}
