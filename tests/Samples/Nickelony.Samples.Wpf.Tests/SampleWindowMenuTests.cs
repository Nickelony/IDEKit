using System.Windows;
using System.Windows.Controls;

namespace Nickelony.Samples.Wpf.Tests;

/// <summary>Covers the menu bar of the window, which the command surface writes and the window adds to.</summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class SampleWindowMenuTests
{
	[TestMethod]
	public async Task TheFileMenu_KeepsExitWhenTheSurfaceWritesTheMenuBarAgain()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				Menu menu = FindMenu(window);

				Assert.IsTrue(HasExit(menu), "The File menu starts with Exit.");

				// A change of theme unloads and loads the bar, and a rebuild of the surface writes it again.
				window.Workbench.Commands.Surface.Rebuild();

				Assert.IsTrue(HasExit(menu), "The File menu written again has Exit.");

				return Task.CompletedTask;
			}
		);
	}

	private static bool HasExit(Menu menu) =>
		menu.Items[0] is MenuItem file && file.Items.OfType<MenuItem>().Any(item => item.Header is "E_xit");

	private static Menu FindMenu(DependencyObject root) => TryFindMenu(root) ?? throw new InvalidOperationException("The window has no menu bar.");

	private static Menu? TryFindMenu(DependencyObject root)
	{
		if (root is Menu menu)
			return menu;

		foreach (object child in LogicalTreeHelper.GetChildren(root))
		{
			if (child is DependencyObject element && TryFindMenu(element) is { } found)
				return found;
		}

		return null;
	}
}
