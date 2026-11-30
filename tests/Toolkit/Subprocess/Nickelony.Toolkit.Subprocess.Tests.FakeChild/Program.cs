using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

// A tool that is asked to stop, reduced to what a stop request reaches: Ctrl+C on Windows and SIGTERM elsewhere. The first argument is
// the mode. "exit" ends the process with code 42 once it is asked to stop, "ignore" answers the request and keeps running, and "leave"
// ends with code 42 like "exit" after it started a descendant in the "idle" mode, which ignores every request and writes nothing.
// "forward-break" and "forward-ctrl-c" end with code 42 like "exit" after they forwarded the request to every process on their console as a
// Ctrl+Break or a Ctrl+C, as a build script does that passes the stop on to its own tools.
// "exit", "ignore" and "leave" write "ready" once their handlers are in place, so a test that waits for the line never asks too early.

string mode = args.Length > 0 ? args[0] : "exit";
bool ignores = mode is "ignore" or "idle";

using var stopRequested = new ManualResetEventSlim();

int forwarded = 0;

Console.CancelKeyPress += (_, eventArgs) =>
{
	eventArgs.Cancel = true;
	HandleStopRequest();
};

using PosixSignalRegistration terminate = PosixSignalRegistration.Create(
	PosixSignal.SIGTERM,
	context =>
	{
		context.Cancel = true;
		HandleStopRequest();
	}
);

if (mode == "leave")
{
	// The descendant shares the standard streams of this process, as a tool that a shell started does, so it holds the pipe open after
	// this process exits.
	var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };

	start.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location);
	start.ArgumentList.Add("idle");

	using Process descendant = Process.Start(start) ?? throw new InvalidOperationException("The descendant did not start.");

	WriteLine($"descendant={descendant.Id}");
}

if (mode != "idle")
	WriteLine("ready");

// The test ends the process when it is done with it, and this wait only keeps a forgotten process from running for ever.
stopRequested.Wait(TimeSpan.FromMinutes(2));

return stopRequested.IsSet ? 42 : 1;

void HandleStopRequest()
{
	if (mode == "idle")
		return;

	if (ignores)
	{
		WriteLine("ignored");
		return;
	}

	// The event is forwarded before anything else, so it is generated while the host is still attached. It reaches this process too,
	// so it forwards once.
	if (mode.StartsWith("forward", StringComparison.Ordinal) && OperatingSystem.IsWindows() && Interlocked.Exchange(ref forwarded, 1) == 0)
		_ = GenerateConsoleCtrlEvent(mode == "forward-break" ? 1u : 0u, 0);

	WriteLine("stopping");

	stopRequested.Set();
}

static void WriteLine(string text)
{
	Console.Out.WriteLine(text);
	Console.Out.Flush();
}

[DllImport("kernel32.dll")]
static extern bool GenerateConsoleCtrlEvent(uint controlEvent, uint processGroupId);
