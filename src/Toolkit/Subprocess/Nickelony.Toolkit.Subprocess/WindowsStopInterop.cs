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
/// <para>
/// The host is on the console of the child while it generates the event, so the event reaches the host as well. A handler
/// that the host registers after the attach answers it while the count of the events the host generated is above zero, and
/// the call waits until it did, because an event that arrives after the host detached finds the default handler, which ends
/// the host. The handler is the one of the process, never removed, and the attach registers it again where the attach
/// dropped it.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class WindowsStopInterop
{
	private const uint CtrlCEvent = 0;

	private const int StandardInputHandle = -10;
	private const int StandardOutputHandle = -11;
	private const int StandardErrorHandle = -12;

	// The longest the call waits for the host to receive its own event, which a host with Ctrl+C disabled never does.
	private static readonly TimeSpan s_ownEventWait = TimeSpan.FromSeconds(1);

	// The handler lives as long as the process, and this field keeps the delegate alive, because the native side holds only its address.
	private static readonly ConsoleCtrlHandler s_answerOwnEvent = AnswerOwnEvent;

	// Attaching and detaching change the console and the standard handles of the whole host process, so two stop requests take turns.
	private static readonly object s_consoleLock = new();

	// The events that this host generated and the handler has not answered yet.
	private static int s_unansweredEvents;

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
			// Attaching gives the host the standard handles of the console of the child, and detaching leaves them stale.
			IntPtr input = GetStdHandle(StandardInputHandle);
			IntPtr output = GetStdHandle(StandardOutputHandle);
			IntPtr error = GetStdHandle(StandardErrorHandle);

			if (!AttachConsole(processId))
				return false;

			try
			{
				// A handler registered before an attach, or at an earlier one, does not answer the events of a later attach, so it is registered after each one, and a handler that
				// survived is removed first, which keeps the list from growing.
				_ = SetConsoleCtrlHandler(s_answerOwnEvent, add: false);

				if (!SetConsoleCtrlHandler(s_answerOwnEvent, add: true))
					return false;

				_ = Interlocked.Increment(ref s_unansweredEvents);

				if (GenerateConsoleCtrlEvent(CtrlCEvent, 0))
				{
					WaitForOwnEvent();
					return true;
				}

				_ = Interlocked.Decrement(ref s_unansweredEvents);

				return false;
			}
			finally
			{
				_ = FreeConsole();

				_ = SetStdHandle(StandardInputHandle, input);
				_ = SetStdHandle(StandardOutputHandle, output);
				_ = SetStdHandle(StandardErrorHandle, error);
			}
		}
	}

	// The event is answered only while the host is attached, because an event that reaches it after FreeConsole finds the default handler and
	// ends the host. The wait ends as soon as the handler answered, which takes microseconds; it runs out only for a host that has Ctrl+C
	// disabled, which never receives the event.
	private static void WaitForOwnEvent()
	{
		var watch = Stopwatch.StartNew();

		while (Volatile.Read(ref s_unansweredEvents) > 0 && watch.Elapsed < s_ownEventWait)
			Thread.Sleep(1);
	}

	// A Ctrl+C that the host did not generate goes on to the handlers registered before this one, which is what happened without it.
	private static bool AnswerOwnEvent(uint controlType)
	{
		if (controlType != CtrlCEvent)
			return false;

		int unanswered = Volatile.Read(ref s_unansweredEvents);

		while (unanswered > 0)
		{
			int seen = Interlocked.CompareExchange(ref s_unansweredEvents, unanswered - 1, unanswered);

			if (seen == unanswered)
				return true;

			unanswered = seen;
		}

		return false;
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

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern IntPtr GetStdHandle(int standardHandle);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetStdHandle(int standardHandle, IntPtr handle);
}
