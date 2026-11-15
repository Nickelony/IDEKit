using System.IO;
using Nickelony.CodeKit.Themes;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers the import of the Visual Studio Code theme files that the sample writes, and the themes that the import lists.</summary>
[STATestClass]
public sealed class SampleThemeImportTests
{
	[TestMethod]
	public async Task ImportTheme_WritesTheFilesReadsThemAndSwitchesToTheNightTheme()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				workbench.Commands.RunCommand(SampleCommandIds.ImportTheme);

				SampleTheme theme = workbench.Tabs.Theme;

				Assert.AreEqual("Nickelony Night", theme.Name);
				Assert.IsTrue(theme.IsDark);
				Assert.AreEqual(ArgbColor.FromRgb(0x16, 0x20, 0x2A), theme.Background);
				Assert.IsNotNull(theme.EditorColors);
				Assert.IsNotNull(theme.SemanticStyles);

				foreach (string file in new[] { SampleThemeFiles.NightFileName, SampleThemeFiles.DayFileName, SampleThemeFiles.DayBaseFileName })
					Assert.IsTrue(File.Exists(Path.Combine(directory.Path, SampleThemeFiles.FolderName, file)), file);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task ToggleTheme_AfterAnImport_StepsThroughEveryThemeOfTheCatalog()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				workbench.Commands.RunCommand(SampleCommandIds.ImportTheme);

				List<string> visited = [workbench.Tabs.Theme.Name];

				for (int index = 0; index < 4; index++)
				{
					workbench.Tabs.ToggleTheme();
					visited.Add(workbench.Tabs.Theme.Name);
				}

				CollectionAssert.AreEqual(new[] { "Nickelony Night", "Light", "Dark", "Nickelony Day", "Nickelony Night" }, visited);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task ImportTheme_Twice_ListsEachThemeOnce()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				workbench.Commands.RunCommand(SampleCommandIds.ImportTheme);
				workbench.Commands.RunCommand(SampleCommandIds.ImportTheme);

				List<string> visited = [];

				for (int index = 0; index < 4; index++)
				{
					workbench.Tabs.ToggleTheme();
					visited.Add(workbench.Tabs.Theme.Name);
				}

				CollectionAssert.AreEqual(new[] { "Light", "Dark", "Nickelony Day", "Nickelony Night" }, visited);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public void FromColorTheme_TheDayTheme_TakesTheOverridesOfItsIncludeAndTheColorsOfTheBase()
	{
		using var directory = new TemporaryDirectory("themes-");

		string dayPath = SampleThemeFiles.Write(directory.Path)[1];
		ColorThemeReadResult result = new ColorThemeReader().ReadFile(dayPath);

		Assert.IsTrue(result.Succeeded, result.Issue?.Message);

		SampleTheme theme = SampleThemes.FromColorTheme(result.Theme);

		Assert.AreEqual("Nickelony Day", theme.Name);
		Assert.IsFalse(theme.IsDark);
		Assert.AreEqual(ArgbColor.FromRgb(0xFF, 0xFD, 0xF7), theme.Background, "The day theme overrides the background of its base.");
		Assert.AreEqual(ArgbColor.FromRgb(0x2B, 0x34, 0x40), theme.Foreground, "The day theme leaves the foreground to its base.");
		Assert.AreEqual(ArgbColor.FromRgb(0x1F, 0x6F, 0xB2), theme.Keyword, "The keyword color comes from the rules of the base.");
		Assert.AreEqual(ArgbColor.FromRgb(0x2E, 0x7D, 0x32), theme.Text);
		Assert.AreEqual(ArgbColor.FromRgb(0xC2, 0x57, 0x0C), theme.Number);
		Assert.AreEqual(ArgbColor.FromRgb(0x9A, 0x62, 0x00), theme.Function);
	}

	[TestMethod]
	public void FromColorTheme_TheNightTheme_ColorsTheGutterTheSelectionTheFindMatchesAndTheDiagnostics()
	{
		using var directory = new TemporaryDirectory("themes-");

		ColorThemeReadResult result = new ColorThemeReader().ReadFile(SampleThemeFiles.Write(directory.Path)[0]);

		Assert.IsTrue(result.Succeeded, result.Issue?.Message);

		SampleTheme theme = SampleThemes.FromColorTheme(result.Theme);
		IReadOnlyDictionary<string, ArgbColor> colors = theme.EditorColors!;

		Assert.IsTrue(theme.IsDark);
		Assert.AreEqual(ArgbColor.FromRgb(0x5C, 0x6E, 0x80), colors["EditorSurfaceLineNumbersForeground"]);
		Assert.AreEqual(new ArgbColor(A: 0x80, R: 0x2F, G: 0x6F, B: 0x9F), colors["EditorSurfaceSelectionBrush"]);
		Assert.AreEqual(new ArgbColor(A: 0x88, R: 0xF2, G: 0xB9, B: 0x3B), colors["FindMatchRendererMatchBrushCurrent"]);
		Assert.AreEqual(ArgbColor.FromRgb(0xFF, 0x6B, 0x6B), colors["DiagnosticsRendererErrorBrush"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x5B, 0xC0, 0xEB), theme.Keyword);
	}
}
