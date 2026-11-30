using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Nickelony.Toolkit.Subprocess;

// A host application that runs the fake child through the runner and cancels the run once the child says it is ready, then reports how the
// run ended on one line of name=value words. The arguments are the path of the child assembly, the child mode, the stop grace period in
// milliseconds, and optionally --console, which gives the host a console of its own as a console application has.

// The stream is opened first, because a console that the host allocates later can replace the standard handles it reads.
await using Stream standardOutput = Console.OpenStandardOutput();

string childAssemblyPath = args[0];
string childMode = args[1];

var stopGracePeriod = TimeSpan.FromMilliseconds(int.Parse(args[2], CultureInfo.InvariantCulture));
bool hasConsole = args.Contains("--console", StringComparer.Ordinal);

if (OperatingSystem.IsWindows())
{
	// A process that the test tools start can have Ctrl+C disabled, and a child inherits that state. The host acts as a desktop
	// application, which has it enabled, so a child that handles the event sees it.
	_ = SetConsoleCtrlHandler(IntPtr.Zero, add: false);

	if (hasConsole)
		_ = AllocConsole();
}

using var cancellation = new CancellationTokenSource();

var request = new ProcessRunRequest
{
	FileName = "dotnet",
	ArgumentList = [childAssemblyPath, childMode],

	// A child with no window of its own shares the console of a host that has one, as a console application's child does.
	CreateNoWindow = !hasConsole,
	CloseStandardInput = true,
	RedirectStandardOutput = true,
	StopGracePeriod = stopGracePeriod,

	// The cancellation runs off the thread that drains the pipe, so the run can stop the child while the drain goes on.
	StandardOutputLineReceived = line =>
	{
		if (line == "ready")
			_ = Task.Run(cancellation.Cancel);
	},
};

ProcessRunResult result = await new ProcessRunner().RunAsync(request, cancellation.Token);

string output = string.Join('|', (result.StandardOutput ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
string exitCode = result.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "none";

string report = $"outcome={result.Outcome} stopped={result.StoppedGracefully} exit={exitCode} output={output}";

await standardOutput.WriteAsync(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(report + Environment.NewLine));
await standardOutput.FlushAsync();

return 0;

[DllImport("kernel32.dll")]
static extern bool AllocConsole();

[DllImport("kernel32.dll")]
static extern bool SetConsoleCtrlHandler(IntPtr handler, [MarshalAs(UnmanagedType.Bool)] bool add);
