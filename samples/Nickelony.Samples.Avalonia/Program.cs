using Avalonia;
using Nickelony.Toolkit.Commands.Mcp;

namespace Nickelony.Samples.Avalonia;

internal static class Program
{
	[STAThread]
	private static int Main(string[] args)
	{
		if (args.Contains(SampleAgentBridge.RelayArgument))
			return CommandMcpRelay.RunAsync(SampleAgentBridge.PipeName).GetAwaiter().GetResult();

		return BuildApplication().StartWithClassicDesktopLifetime(args);
	}

	internal static AppBuilder BuildApplication() => AppBuilder.Configure<SampleApplication>().UsePlatformDetect();
}
