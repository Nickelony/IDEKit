using System.IO;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the state that the sample keeps about its folder in a hidden folder of the folder: the bookmarks of its documents and its open tabs,
/// and that the explorer, the file list, the search and the file watching leave that folder out.
/// </summary>
[STATestClass]
public sealed class SampleWorkspaceStateTests
{
	private const string BookmarksFileName = "bookmarks.json";

	private static string StateFileOf(SampleWorkbench workbench, string fileName) => Path.Combine(workbench.Files.State.StateFolderPath, fileName);

	private static void WriteTabsState(TemporaryDirectory directory, string json)
	{
		string folder = Path.Combine(directory.Path, SampleFiles.StateFolderName);

		Directory.CreateDirectory(folder);
		File.WriteAllText(Path.Combine(folder, SampleFiles.TabsStateFileName), json);
	}

	private static IReadOnlyList<int> StoredBookmarks(SampleWorkbench workbench, string path)
	{
		Assert.IsTrue(new BookmarkWorkspaceStore(workbench.Files.State).TryLoad(DocumentUri.FromLocalPath(path), out IReadOnlyList<int> lineNumbers));
		return lineNumbers;
	}

	[TestMethod]
	public async Task ToggleBookmark_StoresTheBookmarkInTheStateFolder_AndWritesNoFileBesideTheDocument()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				workbench.LuaPane().Session.LineStatus.ToggleBookmark(0);

				Assert.IsTrue(File.Exists(StateFileOf(workbench, BookmarksFileName)));
				Assert.AreSequenceEqual([1], [.. StoredBookmarks(workbench, workbench.Files.LuaPath)]);
				Assert.IsEmpty(Directory.GetFiles(directory.Path, "*.bookmarks", SearchOption.AllDirectories));

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task TheBookmarksOfADocument_ComeBackWhenTheFolderIsOpenedAgain()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Session.LineStatus.ToggleBookmark(pane.Editor.Document.GetLineByNumber(3).Offset);

				return Task.CompletedTask;
			}
		);

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.AreSequenceEqual([3], [.. workbench.LuaPane().Session.LineStatus.BookmarkedLines]);
				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task RenameEntry_OfAnOpenFile_MovesItsBookmarksAndTheTabSavesUnderTheNewName()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string oldPath = Path.Combine(directory.Path, "lib", "util.lua");
				string newPath = Path.Combine(directory.Path, "lib", "helpers.lua");

				SamplePane pane = await workbench.Tabs.OpenAsync(oldPath);

				pane.Session.LineStatus.ToggleBookmark(0);

				await workbench.Entries.RenameEntryAsync(oldPath, "helpers.lua");
				await SampleTestHost.WaitUntilAsync(() => pane.FilePath == newPath, "The tab did not follow the rename.");

				Assert.AreSequenceEqual([1], [.. StoredBookmarks(workbench, newPath)]);
				Assert.IsEmpty(StoredBookmarks(workbench, oldPath));

				pane.Session.LineStatus.ToggleBookmark(pane.Editor.Document.GetLineByNumber(2).Offset);

				Assert.AreSequenceEqual([1, 2], [.. StoredBookmarks(workbench, newPath)]);
				Assert.IsEmpty(StoredBookmarks(workbench, oldPath));
			}
		);
	}

	[TestMethod]
	public async Task RenameEntry_OfAFileWithNoTab_MovesItsBookmarks()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string oldPath = Path.Combine(directory.Path, "lib", "util.lua");
				string newPath = Path.Combine(directory.Path, "lib", "helpers.lua");

				SamplePane pane = await workbench.Tabs.OpenAsync(oldPath);

				pane.Session.LineStatus.ToggleBookmark(0);

				Assert.IsTrue(await workbench.Persister.CloseAsync(pane));

				await workbench.Entries.RenameEntryAsync(oldPath, "helpers.lua");

				Assert.AreSequenceEqual([1], [.. StoredBookmarks(workbench, newPath)]);
				Assert.IsEmpty(StoredBookmarks(workbench, oldPath));
			}
		);
	}

	[TestMethod]
	public async Task RenameEntry_OfAFolder_MovesTheBookmarksOfTheFilesInIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string oldPath = Path.Combine(directory.Path, "lib", "util.lua");
				string newPath = Path.Combine(directory.Path, "library", "util.lua");

				SamplePane pane = await workbench.Tabs.OpenAsync(oldPath);

				pane.Session.LineStatus.ToggleBookmark(0);

				Assert.IsTrue(await workbench.Persister.CloseAsync(pane));

				await workbench.Entries.RenameEntryAsync(Path.Combine(directory.Path, "lib"), "library");

				Assert.AreSequenceEqual([1], [.. StoredBookmarks(workbench, newPath)]);
				Assert.IsEmpty(StoredBookmarks(workbench, oldPath));
			}
		);
	}

	[TestMethod]
	public async Task DeleteEntry_OfAFile_ClearsItsBookmarks_SoADocumentThatTakesTheNameStartsWithNone()
	{
		using var directory = new TemporaryDirectory("sample-");
		string trash = $"{directory.Path}.Trash";

		try
		{
			await SampleTestHost.RunWorkbenchAsync(
				directory,

				async workbench =>
				{
					string util = Path.Combine(directory.Path, "lib", "util.lua");
					SamplePane pane = await workbench.Tabs.OpenAsync(util);

					pane.Session.LineStatus.ToggleBookmark(0);

					Assert.AreSequenceEqual([1], [.. StoredBookmarks(workbench, util)]);

					await workbench.Entries.DeleteEntryAsync(util);

					Assert.IsEmpty(StoredBookmarks(workbench, util));
					Assert.DoesNotContain("util.lua", File.ReadAllText(StateFileOf(workbench, BookmarksFileName)));
				}
			);
		}
		finally
		{
			TemporaryDirectory.DeleteBestEffort(trash);
		}
	}

	[TestMethod]
	public async Task DeleteEntry_OfAFolder_ClearsTheBookmarksOfTheFilesItRemoved_AndKeepsTheOthers()
	{
		using var directory = new TemporaryDirectory("sample-");
		string trash = $"{directory.Path}.Trash";

		try
		{
			await SampleTestHost.RunWorkbenchAsync(
				directory,

				async workbench =>
				{
					string util = Path.Combine(directory.Path, "lib", "util.lua");
					string readme = Path.Combine(directory.Path, "README.md");

					SamplePane utilPane = await workbench.Tabs.OpenAsync(util);
					SamplePane readmePane = await workbench.Tabs.OpenAsync(readme);

					utilPane.Session.LineStatus.ToggleBookmark(0);
					readmePane.Session.LineStatus.ToggleBookmark(0);

					Assert.IsTrue(await workbench.Persister.CloseAsync(utilPane));

					await workbench.Entries.DeleteEntryAsync(Path.Combine(directory.Path, "lib"));

					Assert.IsEmpty(StoredBookmarks(workbench, util));
					Assert.AreSequenceEqual([1], [.. StoredBookmarks(workbench, readme)]);
				}
			);
		}
		finally
		{
			TemporaryDirectory.DeleteBestEffort(trash);
		}
	}

	[TestMethod]
	public async Task TheOpenTabs_AreRememberedInTheirOrderAndComeBackWithTheActiveTabActive()
	{
		using var directory = new TemporaryDirectory("sample-");

		string readme = Path.Combine(directory.Path, "README.md");
		string util = Path.Combine(directory.Path, "lib", "util.lua");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				await workbench.Tabs.OpenAsync(readme);
				await workbench.Tabs.OpenAsync(util);
				await workbench.Tabs.OpenAsync(readme);
			}
		);

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.AreSequenceEqual(
					[workbench.Files.LuaPath, workbench.Files.SettingsPath, readme, util],
					[.. workbench.Tabs.Panes.Select(pane => pane.FilePath)]
				);

				Assert.AreEqual(readme, workbench.Tabs.ActivePane?.FilePath);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task ATabThatOpens_IsRememberedAtOnce_WithoutWaitingForTheClose()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				await workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "README.md"));

				await SampleTestHost.WaitUntilAsync(
					() => File.Exists(StateFileOf(workbench, SampleFiles.TabsStateFileName)) && ReadTabsState(workbench).Contains("README.md"),
					"The tabs were not written."
				);
			}
		);
	}

	[TestMethod]
	public async Task Restore_SkipsAFileThatIsGone_AndOpensTheOthersInTheirOrder()
	{
		using var directory = new TemporaryDirectory("sample-");

		string readme = Path.Combine(directory.Path, "README.md");
		string util = Path.Combine(directory.Path, "lib", "util.lua");

		_ = new SampleFiles(directory.Path);
		WriteTabsState(directory, """{ "version": 1, "tabs": ["README.md", "gone.lua", "lib/util.lua"], "active": "lib/util.lua" }""");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.AreSequenceEqual([readme, util], [.. workbench.Tabs.Panes.Select(pane => pane.FilePath)]);
				Assert.AreEqual(util, workbench.Tabs.ActivePane?.FilePath);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task Restore_WhenTheActiveFileIsGone_ActivatesTheFirstRestoredTab()
	{
		using var directory = new TemporaryDirectory("sample-");
		string readme = Path.Combine(directory.Path, "README.md");

		_ = new SampleFiles(directory.Path);
		WriteTabsState(directory, """{ "version": 1, "tabs": ["README.md", "lib/util.lua"], "active": "gone.lua" }""");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.AreEqual(readme, workbench.Tabs.ActivePane?.FilePath);
				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task Restore_OfAnEmptyList_OpensNoTab()
	{
		using var directory = new TemporaryDirectory("sample-");

		_ = new SampleFiles(directory.Path);
		WriteTabsState(directory, """{ "version": 1, "tabs": [], "active": null }""");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.IsEmpty(workbench.Tabs.Panes);
				Assert.IsNull(workbench.Tabs.ActivePane);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task Restore_WithNoStateFile_OpensTheScriptAndTheSettings()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.AreSequenceEqual(
					[workbench.Files.LuaPath, workbench.Files.SettingsPath],
					[.. workbench.Tabs.Panes.Select(pane => pane.FilePath)]
				);

				Assert.AreEqual(workbench.Files.LuaPath, workbench.Tabs.ActivePane?.FilePath);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	[DataRow("{ this is not json", DisplayName = "NotJson")]
	[DataRow("""{ "version": 2, "tabs": ["README.md"], "active": "README.md" }""", DisplayName = "UnknownVersion")]
	[DataRow("""{ "version": 1, "tabs": null, "active": null }""", DisplayName = "NullTabs")]
	[DataRow("""{ "version": 1, "active": null }""", DisplayName = "NoTabs")]
	[DataRow("""{ "version": 1, "tabs": ["README.md", null], "active": null }""", DisplayName = "NullTab")]
	[DataRow("""{ "version": 1, "tabs": ["README.md", "  "], "active": null }""", DisplayName = "BlankTab")]
	public async Task Restore_OfAStateFileItCannotUse_OpensTheStartingTabs_AndNeverWritesOverTheFile(string content)
	{
		using var directory = new TemporaryDirectory("sample-");

		_ = new SampleFiles(directory.Path);
		WriteTabsState(directory, content);

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				Assert.AreSequenceEqual(
					[workbench.Files.LuaPath, workbench.Files.SettingsPath],
					[.. workbench.Tabs.Panes.Select(pane => pane.FilePath)]
				);

				Assert.Contains("could not be read", workbench.StatusBar.Message);

				await workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "README.md"));
			}
		);

		Assert.AreEqual(content, File.ReadAllText(Path.Combine(directory.Path, SampleFiles.StateFolderName, SampleFiles.TabsStateFileName)));
	}

	[TestMethod]
	public async Task TheStateFolder_IsLeftOutOfTheExplorerAndTheSearch()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				workbench.LuaPane().Session.LineStatus.ToggleBookmark(0);

				Assert.IsTrue(File.Exists(StateFileOf(workbench, BookmarksFileName)));
				Assert.DoesNotContain(SampleFiles.StateFolderName, workbench.Explorer.Root.Children.Select(node => node.Name));

				// The bookmark file holds the word "documents", and the search reads every file of the folder that has a known language.
				LocationsReading reading = workbench.FindAndReplace.FindInFiles(new FindInFilesArguments(new SampleSearchOptions("documents")));

				Assert.IsFalse(reading.Locations.Any(location => workbench.Files.IsInStateFolder(location.Path)));

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public void IsInStateFolder_IsTrueBelowTheStateFolderOnly()
	{
		using var directory = new TemporaryDirectory("sample-");
		var files = new SampleFiles(directory.Path);

		Assert.IsTrue(files.IsInStateFolder(Path.Combine(directory.Path, SampleFiles.StateFolderName, "tabs.json")));
		Assert.IsTrue(files.IsInStateFolder(Path.Combine(directory.Path, SampleFiles.StateFolderName)));
		Assert.IsFalse(files.IsInStateFolder(Path.Combine(directory.Path, SampleFiles.StateFolderName + "2", "tabs.json")));
		Assert.IsFalse(files.IsInStateFolder(files.LuaPath));
		Assert.IsFalse(files.IsInStateFolder("not a full path"));
	}

	private static string ReadTabsState(SampleWorkbench workbench)
	{
		try
		{
			using var stream = new FileStream(
				path: StateFileOf(workbench, SampleFiles.TabsStateFileName),
				mode: FileMode.Open,
				access: FileAccess.Read,
				share: FileShare.ReadWrite | FileShare.Delete
			);

			using var reader = new StreamReader(stream);

			return reader.ReadToEnd();
		}
		catch (IOException)
		{
			return string.Empty;
		}
	}
}
