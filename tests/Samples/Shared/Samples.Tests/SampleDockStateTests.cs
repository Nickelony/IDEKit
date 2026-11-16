using System.IO;
using System.Text.Json;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers what the sample does with the remembered dock layout that it cannot read back.</summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class SampleDockStateTests
{
	private static string LayoutPathOf(TemporaryDirectory directory) =>
		Path.Combine(directory.Path, SampleFiles.StateFolderName, SampleDockState.FileName);

	private static void WriteLayoutFile(TemporaryDirectory directory, string json)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(LayoutPathOf(directory))!);
		File.WriteAllText(LayoutPathOf(directory), json);
	}

	// The save that replaces the file runs after the window opens, and a reader may meet the file while the writer publishes it.
	private static SampleDockLayout? ReadLayoutFile(TemporaryDirectory directory)
	{
		try
		{
			return JsonSerializer.Deserialize(File.ReadAllText(LayoutPathOf(directory)), SampleDockSerialization.Default.SampleDockLayout);
		}
		catch (Exception exception) when (exception is IOException or JsonException)
		{
			return null;
		}
	}

	[TestMethod]
	[DataRow("{\"version\": 999, \"editors\": {}, \"panels\": []}", DisplayName = "another version")]
	[DataRow("{\"version\": 1, \"editors\": ", DisplayName = "damaged text")]
	[DataRow("null", DisplayName = "the JSON value null")]
	public async Task ALayoutFileThatCannotBeReadBack_StartsWithTheDefaultLayout_ReplacesTheFile_AndShowsNoMessage(string json)
	{
		using var directory = new TemporaryDirectory("sample-");

		WriteLayoutFile(directory, json);

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				await SampleTestHost.WaitUntilAsync(
					() => ReadLayoutFile(directory) is { Version: SampleDockLayout.CurrentVersion },
					"The file was not replaced."
				);

				Assert.AreEqual(string.Empty, window.Workbench.StatusBar.Message);
				Assert.HasCount(1, window.Workbench.Tabs.Layout.Groups);

				SamplePane pane = await window.Workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "README.md"));

				_ = await window.Workbench.Tabs.SplitAsync(pane);

				Assert.HasCount(2, window.Workbench.Tabs.Layout.Groups);

				await SampleTestHost.WaitUntilAsync(
					() => ReadLayoutFile(directory)?.Editors.Groups.Count == 2,
					"The next arrangement was not remembered."
				);

				Assert.DoesNotContain("layout", window.Workbench.StatusBar.Message);
			}
		);
	}

	[TestMethod]
	public async Task ALayoutFileWhoseArrangementCannotBeApplied_StartsWithTheDefaultLayout_AndShowsWhy()
	{
		using var directory = new TemporaryDirectory("sample-");

		// A null group is no exception type that the arranger names, so the restore must catch every non-fatal exception, not one kind.
#if AVALONIA
		const string panels = "[]";
#else
		const string panels = "\"\"";
#endif

		WriteLayoutFile(directory, "{\"version\": 1, \"editors\": {\"groups\": [null]}, \"panels\": " + panels + "}");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				await SampleTestHost.WaitUntilAsync(
					() => window.Workbench.StatusBar.Message.Contains("could not be applied", StringComparison.Ordinal),
					"The window said nothing."
				);

				await SampleTestHost.WaitUntilAsync(
					() => ReadLayoutFile(directory) is { Version: SampleDockLayout.CurrentVersion } layout && layout.Editors.Groups.All(group => group is not null),
					"The file was not replaced."
				);

				Assert.HasCount(1, window.Workbench.Tabs.Layout.Groups);
			}
		);
	}

	[TestMethod]
	public async Task ALayoutFileThatCannotBeOpened_StaysAsItIs_AndShowsWhy()
	{
		using var directory = new TemporaryDirectory("sample-");

		// A folder where the file belongs cannot be read as a file, which stands for a file that another process holds or a disk that fails:
		// the file may be intact, so nothing replaces it.
		Directory.CreateDirectory(LayoutPathOf(directory));

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				await SampleTestHost.WaitUntilAsync(
					() => window.Workbench.StatusBar.Message.Contains("could not be read", StringComparison.Ordinal),
					"The window said nothing."
				);

				SamplePane pane = await window.Workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "README.md"));

				_ = await window.Workbench.Tabs.SplitAsync(pane);

				await Task.Delay(300);

				Assert.IsTrue(Directory.Exists(LayoutPathOf(directory)));
			}
		);
	}

	[TestMethod]
	public async Task ALayoutSavedByName_SurvivesARestart()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				window.DockState.SaveLayout("review");

				await SampleTestHost.WaitUntilAsync(
					() => ReadLayoutFile(directory)?.Layouts?.Layouts?.Any(layout => layout.Name == "review") == true,
					"The layout was not remembered."
				);
			}
		);

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				await SampleTestHost.WaitUntilAsync(() => window.DockState.Layouts.Find("review") is not null, "The saved layout did not come back.");
				Assert.AreEqual("review", window.DockState.Layouts.ActiveName);
			}
		);
	}
}
