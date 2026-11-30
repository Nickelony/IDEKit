using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.Subprocess;

/// <summary>
/// Asks a Windows process to end by itself: it closes the window of a windowed process and sends Ctrl+C to the console
/// of a console process.
/// </summary>
/// <remarks>
/// <para>
/// A console control event reaches every process on the console it is generated on, so the call is safe only when that
/// console is the child's alone. The host attaches to the console of the child, which a process can do only when it has no
/// console of its own, generates the event there and detaches again. A host that has a console, such as a console
/// application or a test host started from a terminal, shares it with the shell or the tool that started it, and the event
/// would end them too, so the call sends nothing and the caller falls back to terminating the child.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class WindowsStopInterop
{
	private const uint CtrlCEvent = 0;

	// The host receives the event it generates, because it is attached to the console of the child while it does. The wait only bounds a
	// delivery that never comes; the event arrives within microseconds.
	private static readonly TimeSpan s_hostDeliveryWait = TimeSpan.FromMilliseconds(500);

	// Attaching and detaching change the console of the whole host process, so two stop requests take turns.
	private static readonly object s_consoleLock = new();

	private delegate bool ConsoleCtrlHandler(uint controlType);

	/// <summary>Closes the main window of the process, or else sends Ctrl+C to its console.</summary>
	/// <returns><see langword="true"/> when the request was delivered; otherwise, <see langword="false"/>.</returns>
	internal static bool TrySend(Process process)
	{
		try
		{
			return !process.HasExited && (process.CloseMainWindow() || TrySendCtrlC((uint)process.Id));
		}
		catch (Exception exception) when (exception is (InvalidOperationException and not ObjectDisposedException) or Win32Exception)
		{
			// The process ended or cannot be inspected, so nothing was delivered.
			return false;
		}
	}

	// AttachConsole fails with access denied for a host that has a console of its own, which is the case that must send nothing.
	private static bool TrySendCtrlC(uint processId)
	{
		lock (s_consoleLock)
		{
			if (!AttachConsole(processId))
				return false;

			try
			{
				return GenerateEventWhileAnswering();
			}
			finally
			{
				_ = FreeConsole();
			}
		}
	}

	// The host joined the console of the child, so the event reaches the host too. The handler answers it, so the host is not ended, and
	// it stays registered until the answer, because the event can arrive after the call that generated it returned.
	private static bool GenerateEventWhileAnswering()
	{
		// Nothing disposes the event: it holds no kernel object until a wait handle is asked for, and a late delivery must not meet a disposed one.
		var hostReceived = new ManualResetEventSlim();

		ConsoleCtrlHandler handler = controlType =>
		{
			if (controlType != CtrlCEvent)
				return false;

			hostReceived.Set();
			return true;
		};

		if (!SetConsoleCtrlHandler(handler, add: true))
			return false;

		try
		{
			if (!GenerateConsoleCtrlEvent(CtrlCEvent, 0))
				return false;

			_ = hostReceived.Wait(s_hostDeliveryWait);

			return true;
		}
		finally
		{
			_ = SetConsoleCtrlHandler(handler, add: false);
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool AttachConsole(uint processId);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool FreeConsole();

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GenerateConsoleCtrlEvent(uint controlEvent, uint processGroupId);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetConsoleCtrlHandler(ConsoleCtrlHandler handler, [MarshalAs(UnmanagedType.Bool)] bool add);
}
