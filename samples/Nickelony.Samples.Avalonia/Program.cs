using Avalonia;
using Nickelony.Toolkit.Commands.Mcp;

namespace Nickelony.Samples.Avalonia;

internal static class Program
{
	[STAThread]
	private static int Main(string[] args)
	{
		if (args.Contains(SampleWorkbench.AgentRelayArgument))
			return CommandMcpRelay.RunAsync(SampleWorkbench.AgentBridgeName).GetAwaiter().GetResult();

		return BuildApplication().StartWithClassicDesktopLifetime(args);
	}

	internal static AppBuilder BuildApplication() => AppBuilder.Configure<SampleApplication>().UsePlatformDetect();
}
