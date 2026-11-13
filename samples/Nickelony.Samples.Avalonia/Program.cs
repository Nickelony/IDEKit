using Avalonia;
using Nickelony.Toolkit.Commands.Mcp;
using Nickelony.Toolkit.Subprocess;

namespace Nickelony.Samples.Avalonia;

internal static class Program
{
	[STAThread]
	private static int Main(string[] args)
	{
		if (args.Length > 0 && args[0] == FakeCompiler.Argument)
			return FakeCompiler.RunAsProcess(args[1..]);

		if (args.Contains(SampleAgentBridge.RelayArgument))
			return CommandMcpRelay.RunAsync(SampleAgentBridge.PipeName).GetAwaiter().GetResult();

		ApplyLoginShellEnvironment();

		return BuildApplication().StartWithClassicDesktopLifetime(args);
	}

	// A sample opened from the Finder or a desktop launcher has the bare environment of the session, so it reads the login shell once and the language
	// servers that need dotnet or node on the PATH of a terminal start. The read does nothing on Windows and in a sample started from a terminal.
	private static void ApplyLoginShellEnvironment()
	{
		if (!LoginShellEnvironmentReader.IsNeeded)
			return;

		var options = new LoginShellEnvironmentOptions { Timeout = TimeSpan.FromSeconds(5) };
		LoginShellEnvironmentResult result = new LoginShellEnvironmentReader(options).ReadAsync().GetAwaiter().GetResult();

		if (result.Outcome is LoginShellEnvironmentOutcome.Read)
			result.ApplyToCurrentProcess();
	}

	internal static AppBuilder BuildApplication() => AppBuilder.Configure<SampleApplication>().UsePlatformDetect();
}
