using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>Asks a Linux or macOS process to end by itself by sending it <c>SIGTERM</c>.</summary>
/// <remarks>
/// The signal goes to the process alone and never to its process group, because the child shares the group of the host
/// unless it made its own, and a signal to that group would end the host.
/// </remarks>
internal static class PosixStopInterop
{
	// SIGTERM is 15 on Linux and macOS.
	private const int Sigterm = 15;

	/// <summary>Sends <c>SIGTERM</c> to the process.</summary>
	/// <returns><see langword="true"/> when the signal was delivered; otherwise, <see langword="false"/>.</returns>
	internal static bool TrySend(Process process)
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
			return false;

		try
		{
			return !process.HasExited && Kill(process.Id, Sigterm) == 0;
		}
		catch (Exception exception)
			when (exception is (InvalidOperationException and not ObjectDisposedException) or DllNotFoundException or EntryPointNotFoundException)
		{
			// The process ended, or the system has no libc to ask, so nothing was delivered.
			return false;
		}
	}

	[DllImport("libc", EntryPoint = "kill", SetLastError = true)]
	private static extern int Kill(int processId, int signal);
}
