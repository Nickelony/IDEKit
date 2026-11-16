using Avalonia;
using Avalonia.Media;
using Nickelony.Toolkit.TreeList.Avalonia;

namespace Nickelony.Samples.Avalonia.Tests;

/// <summary>
/// Covers how the explorer takes its look from the keys of the tree list: the theme picker of the sample restyles
/// it through the theme of the package, and a key that the application defines wins.
/// </summary>
[TestClass]
public sealed class SampleWindowTreeListThemeTests
{
	[TestMethod]
	public async Task ToggleTheme_RestylesTheExplorerBetweenTheLightAndTheDarkValuesOfTheKeys()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				window.Workbench.Tabs.SetTheme("Light");
				Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), BackgroundOf(window));

				window.Workbench.Tabs.SetTheme("Dark");
				Assert.AreEqual(Color.FromRgb(0x25, 0x25, 0x26), BackgroundOf(window));

				window.Workbench.Tabs.SetTheme("Light");
				Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), BackgroundOf(window));

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task AKeyOfTheApplication_WinsOverBothVariantsOfThePackage_UntilItIsRemoved()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				window.Workbench.Tabs.SetTheme("Dark");

				Application.Current!.Resources[TreeListResourceKeys.TreeListViewBackground] = new SolidColorBrush(Colors.Magenta);

				try
				{
					Assert.AreEqual(Colors.Magenta, BackgroundOf(window));

					window.Workbench.Tabs.SetTheme("Light");
					Assert.AreEqual(Colors.Magenta, BackgroundOf(window));
				}
				finally
				{
					_ = Application.Current.Resources.Remove(TreeListResourceKeys.TreeListViewBackground);
				}

				Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), BackgroundOf(window));

				return Task.CompletedTask;
			}
		);
	}

	private static Color BackgroundOf(SampleWindow window) => ((ISolidColorBrush)window.ExplorerView.Background!).Color;
}
