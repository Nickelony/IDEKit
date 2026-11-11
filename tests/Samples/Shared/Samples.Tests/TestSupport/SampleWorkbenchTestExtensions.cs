#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Reaches the two tabs that every workbench opens with its window.</summary>
internal static class SampleWorkbenchTestExtensions
{
	/// <summary>The pane of the sample script.</summary>
	/// <exception cref="InvalidOperationException">The tab of the script is closed.</exception>
	internal static SamplePane LuaPane(this SampleWorkbench workbench) =>
		workbench.Tabs.Panes.Find(workbench.Files.LuaPath) ?? throw new InvalidOperationException("The tab of the sample script is closed.");

	/// <summary>The pane of the settings file.</summary>
	/// <exception cref="InvalidOperationException">The tab of the settings file is closed.</exception>
	internal static SamplePane SettingsPane(this SampleWorkbench workbench) =>
		workbench.Tabs.Panes.Find(workbench.Files.SettingsPath) ?? throw new InvalidOperationException("The tab of the settings is closed.");

	/// <summary>The labels of the rows the explorer shows, from the top.</summary>
	internal static string[] ExplorerLabels(this SampleWorkbench workbench) =>
		[.. workbench.Explorer.Controller.GetRows(0, workbench.Explorer.Controller.RowCount).Select(row => row.Descriptor.Label)];
}
