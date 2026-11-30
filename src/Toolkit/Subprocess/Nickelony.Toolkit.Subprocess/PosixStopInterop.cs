using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>Sends a signal to a Linux or macOS process: <c>SIGTERM</c> to ask it to end by itself, <c>SIGKILL</c> to end it.</summary>
/// <remarks>
/// The signal goes to one process and never to its process group, because the child shares the group of the host
/// unless it made its own, and a signal to that group would end the host.
/// </remarks>
internal static class PosixStopInterop
{
	// The numbers of SIGKILL and SIGTERM are the same on Linux and macOS, and the number of SIGSTOP is not.
	private const int Sigkill = 9;
	private const int Sigterm = 15;
	private const int SigstopLinux = 19;
	private const int SigstopMacOS = 17;

	/// <summary>Sends <c>SIGTERM</c> to the process.</summary>
	/// <returns><see langword="true"/> when the signal was delivered; otherwise, <see langword="false"/>.</returns>
	internal static bool TrySend(Process process)
	{
		try
		{
			return !process.HasExited && TrySignal(process.Id, Sigterm);
		}
		catch (InvalidOperationException exception) when (exception is not ObjectDisposedException)
		{
			// The process ended, so nothing was delivered.
			return false;
		}
	}

	/// <summary>Sends <c>SIGSTOP</c> to a process, so that it forks no more children before the caller ends it.</summary>
	internal static bool TryPause(int processId) => TrySignal(processId, OperatingSystem.IsMacOS() ? SigstopMacOS : SigstopLinux);

	/// <summary>Sends <c>SIGKILL</c> to a process that the caller identified before it was orphaned.</summary>
	internal static bool TryEnd(int processId) => TrySignal(processId, Sigkill);

	private static bool TrySignal(int processId, int signal)
	{
		if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
			return false;

		try
		{
			return Kill(processId, signal) == 0;
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			// The system has no libc to ask, so nothing was delivered.
			return false;
		}
	}

	[DllImport("libc", EntryPoint = "kill", SetLastError = true)]
	private static extern int Kill(int processId, int signal);
}
