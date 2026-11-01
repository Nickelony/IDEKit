using System.Windows;
using Nickelony.Toolkit.Commands.Mcp;

namespace Nickelony.Samples.Wpf;

internal static class Program
{
	[STAThread]
	private static int Main(string[] args)
	{
		if (args.Contains(SampleWorkbench.AgentRelayArgument))
			return CommandMcpRelay.RunAsync(SampleWorkbench.AgentBridgeName).GetAwaiter().GetResult();

		var application = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
		application.Startup += async (_, _) => await ShowMainWindowAsync(args);

		return application.Run();
	}

	private static async Task ShowMainWindowAsync(string[] args)
	{
		SampleWorkbench workbench = await SampleWorkbench.CreateAsync(SampleFiles.FromCommandLine(args), SampleServerOptions.FromEnvironment());
		var window = new SampleWindow(workbench);

		Application.Current.MainWindow = window;
		window.Show();
	}
}
