using System.Runtime.InteropServices;

// A tool that is asked to stop, reduced to what a stop request reaches: Ctrl+C on Windows and SIGTERM elsewhere. The first argument is
// the mode. "exit" ends the process with code 42 once it is asked to stop, and "ignore" answers the request and keeps running. Both
// write "ready" once their handlers are in place, so a test that waits for the line never asks too early.

bool ignores = args.Length > 0 && args[0] == "ignore";

using var stopRequested = new ManualResetEventSlim();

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

WriteLine("ready");

// The test ends the process when it is done with it, and this wait only keeps a forgotten process from running for ever.
stopRequested.Wait(TimeSpan.FromMinutes(2));

return stopRequested.IsSet ? 42 : 1;

void HandleStopRequest()
{
	if (ignores)
	{
		WriteLine("ignored");
		return;
	}

	WriteLine("stopping");
	stopRequested.Set();
}

static void WriteLine(string text)
{
	Console.Out.WriteLine(text);
	Console.Out.Flush();
}
