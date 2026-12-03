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
/// The host is on the console of the child while it generates the event, so the event reaches the host as well, and so can
/// any event that a process on that console forwards. A host that has no console of its own gets no event that is meant for
/// it, so a handler that the host registers after the attach answers every control type, whatever the count, while the host
/// is attached. The call waits until the handler answered the event of this call and then until no event has reached the
/// handler for a quiet period, and only then detaches, so an event that the console dispatched late still lands while the
/// host is attached. The wait is bounded, and a host whose Ctrl+C is disabled, which never receives its own event, pays the
/// whole bound. A debugger intercepts the event, so under a debugger the call sends nothing and the caller terminates the
/// child.
/// </para>
/// <para>
/// The model is observed behavior that the operating system does not document, seen with the fake host of the tests. A
/// handler registered before an attach, or at an earlier one, did not answer the events of a later attach, and the host ended
/// with code <c>0xC000013A</c>. In runs that detached as soon as the own event was answered, the host ended in some runs
/// of a stop, which the wait removed. The handler also answers every event for thirty seconds after the detach. That window
/// rests on the assumption that a handler that stays registered answers an event that arrives after the detach, and the
/// observation above says that it did not in those runs, so the window is not verified to protect anything; only the
/// attached time is.
/// </para>
/// <para>
/// The risk that remains is suspected and was not reproduced: an event that the console dispatches to the host later than the
/// bound or the quiet period, such as from a thread that waits on the loader lock while a native library loads, would find the
/// default handler after the detach and end the host. It is narrow, because the console dispatches the events of one
/// generation within microseconds. A helper process that attaches and sends, so that the host never attaches, would remove it.
/// </para>
/// <para>
/// A close of the console window, <c>CTRL_CLOSE_EVENT</c>, ends the process once the handler returns, whatever the handler
/// answers. A child that has a visible console window, which is the case when the request does not set
/// <see cref="ProcessRunRequest.CreateNoWindow"/>, therefore gets no Ctrl+C: the call detaches and sends nothing.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class WindowsStopInterop
{
	private const uint CtrlCEvent = 0;

	private const int StandardInputHandle = -10;
	private const int StandardOutputHandle = -11;
	private const int StandardErrorHandle = -12;

	// The longest the call stays attached for the event of its own request and the quiet period together, which a host with Ctrl+C
	// disabled, and so with no event of its own, uses up.
	private static readonly TimeSpan s_ownEventTimeout = TimeSpan.FromSeconds(1);

	// How long the host stays attached with no event reaching the handler.
	private static readonly TimeSpan s_quietPeriod = TimeSpan.FromMilliseconds(100);

	// How long after the last detach the handler still answers every event.
	private static readonly long s_answerAfterDetachTicks = 30 * Stopwatch.Frequency;

	// The handler lives as long as the process, and this field keeps the delegate alive, because the native side holds only its address.
	private static readonly ConsoleCtrlHandler s_answerEvent = AnswerEvent;

	// The handler wakes the call that waits for the event of its own stop through this object.
	private static readonly object s_answered = new();

	// The events that this host generated and the handler has not answered yet.
	private static int s_unansweredEvents;

	// The Stopwatch timestamp of the last event that reached the handler.
	private static long s_lastEventTicks;

	// The Stopwatch timestamp until which the handler answers every event: unbounded while the host is attached, zero before the first
	// stop.
	private static long s_answerUntil;

	private delegate bool ConsoleCtrlHandler(uint controlType);

	/// <summary>
	/// The lock that serializes the attach and the detach, which change the console and the standard handles of the whole host
	/// process. Every start of the runner except a shell launch takes it too, so the child does not join the console of another.
	/// </summary>
	internal static object ConsoleLock { get; } = new();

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
		// A debugger intercepts a control event before the handlers of the process, so the event may never reach the handler that the
		// host waits for, and nothing is sent.
		if (Debugger.IsAttached || IsDebuggerPresent())
			return false;

		lock (ConsoleLock)
		{
			// Attaching gives the host the standard handles of the console of the child, and detaching leaves them stale.
			IntPtr input = GetStdHandle(StandardInputHandle);
			IntPtr output = GetStdHandle(StandardOutputHandle);
			IntPtr error = GetStdHandle(StandardErrorHandle);

			if (!AttachConsole(processId))
				return false;

			Volatile.Write(ref s_answerUntil, long.MaxValue);

			try
			{
				// The attach drops the handlers registered before it, so the host registers the handler again after every attach, and
				// that takes away the console handlers the host had, such as Console.CancelKeyPress and the console lifetime of a
				// generic host, for the rest of the process.
				_ = SetConsoleCtrlHandler(s_answerEvent, add: false);

				if (!SetConsoleCtrlHandler(s_answerEvent, add: true))
					return false;

				// A visible console window closes with the console, and a close ends the host whatever the handler answers.
				if (IsWindowVisible(GetConsoleWindow()))
					return false;

				int target = Interlocked.Increment(ref s_unansweredEvents) - 1;

				if (!GenerateConsoleCtrlEvent(CtrlCEvent, 0))
				{
					_ = Interlocked.Decrement(ref s_unansweredEvents);
					return false;
				}

				WaitUntilQuiet(target);

				return true;
			}
			finally
			{
				_ = FreeConsole();

				_ = SetStdHandle(StandardInputHandle, input);
				_ = SetStdHandle(StandardOutputHandle, output);
				_ = SetStdHandle(StandardErrorHandle, error);

				Volatile.Write(ref s_answerUntil, Stopwatch.GetTimestamp() + s_answerAfterDetachTicks);
			}
		}
	}

	// The host stays attached until the handler answered the event of this call, which takes microseconds, and then until no event has
	// reached it for the quiet period, so an event that the console dispatched late, or one that a process on the console forwards,
	// lands while the host is attached. A leftover count of an event that never came does not delay the first wait. The whole wait is
	// bounded, and it runs out only for a host with Ctrl+C disabled, which never receives its own event.
	private static void WaitUntilQuiet(int target)
	{
		long start = Stopwatch.GetTimestamp();

		lock (s_answered)
		{
			while (Volatile.Read(ref s_unansweredEvents) > target)
			{
				TimeSpan remaining = s_ownEventTimeout - Stopwatch.GetElapsedTime(start);

				if (remaining <= TimeSpan.Zero)
					return;

				_ = Monitor.Wait(s_answered, (int)Math.Ceiling(remaining.TotalMilliseconds));
			}
		}

		long quietStart = Stopwatch.GetTimestamp();

		while (Stopwatch.GetElapsedTime(start) < s_ownEventTimeout)
		{
			long lastEvent = Math.Max(Volatile.Read(ref s_lastEventTicks), quietStart);

			if (Stopwatch.GetElapsedTime(lastEvent) >= s_quietPeriod)
				return;

			Thread.Sleep(10);
		}
	}

	private static bool AnswerEvent(uint controlType)
	{
		long until = Volatile.Read(ref s_answerUntil);

		if (until == 0 || (until != long.MaxValue && Stopwatch.GetTimestamp() > until))
			return false;

		Volatile.Write(ref s_lastEventTicks, Stopwatch.GetTimestamp());

		if (controlType == CtrlCEvent)
		{
			int unanswered = Volatile.Read(ref s_unansweredEvents);

			while (unanswered > 0)
			{
				int seen = Interlocked.CompareExchange(ref s_unansweredEvents, unanswered - 1, unanswered);

				if (seen == unanswered)
					break;

				unanswered = seen;
			}

			lock (s_answered)
				Monitor.PulseAll(s_answered);
		}

		return true;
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

	[DllImport("kernel32.dll")]
	private static extern IntPtr GetConsoleWindow();

	[DllImport("kernel32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsDebuggerPresent();

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindowVisible(IntPtr window);
}
