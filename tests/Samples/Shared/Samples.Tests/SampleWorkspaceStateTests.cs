using System.IO;
using System.Text.Json;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the state that the sample keeps about its folder in a hidden folder of the folder:
/// the bookmarks of its documents and its open tabs, and that the explorer, the file list, the search and the file
/// watching leave that folder out.
/// </summary>
[STATestClass]
public sealed class SampleWorkspaceStateTests
{
	private const string BookmarksFileName = "bookmarks.json";

	private static string StateFileOf(SampleWorkbench workbench, string fileName) => Path.Combine(workbench.Files.State.StateFolderPath, fileName);

	private static void WriteTabsState(TemporaryFolder directory, string json)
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
		using var directory = new TemporaryFolder("sample-");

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
		using var directory = new TemporaryFolder("sample-");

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
				Assert.AreSequenceEqual([3], [.. workbench.LuaPane().Session.LineStatus.BookmarkedLineNumbers]);
				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task SavingTheDocument_StoresTheBookmarkOfALineThatAnEditMoved()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Session.LineStatus.ToggleBookmark(pane.Editor.Document.GetLineByNumber(3).Offset);

				// The edit moves the bookmark down a line and raises no Changed, so only the save brings the stored number along.
				pane.Editor.Document.Insert(0, "-- header\n");

				Assert.AreSequenceEqual([4], [.. pane.Session.LineStatus.BookmarkedLineNumbers]);
				Assert.AreSequenceEqual([3], [.. StoredBookmarks(workbench, workbench.Files.LuaPath)]);

				Assert.IsTrue(await workbench.Persister.SaveAsync(pane));

				Assert.AreSequenceEqual([4], [.. StoredBookmarks(workbench, workbench.Files.LuaPath)]);
			}
		);
	}

	[TestMethod]
	public async Task SaveAs_StoresTheMovedBookmarksUnderTheNewFile_AndLeavesTheEntryOfTheOldFile()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				string oldPath = workbench.Files.LuaPath;
				string newPath = Path.Combine(directory.Path, "copy.lua");

				pane.Session.LineStatus.ToggleBookmark(pane.Editor.Document.GetLineByNumber(3).Offset);
				pane.Editor.Document.Insert(0, "-- header\n");

				Assert.IsNull(await workbench.Persister.WriteAsAsync(pane, newPath));
				Assert.AreEqual(newPath, pane.FilePath);

				// The old file keeps its text, so its bookmark stays where its text has it; the new file holds the edited text.
				Assert.AreSequenceEqual([3], [.. StoredBookmarks(workbench, oldPath)]);
				Assert.AreSequenceEqual([4], [.. StoredBookmarks(workbench, newPath)]);
			}
		);
	}

	[TestMethod]
	public async Task AnAutosave_StoresTheMovedBookmarksUnderTheSameFile()
	{
		using var directory = new TemporaryFolder("sample-");

		var files = new SampleFiles(directory.Path);

		File.WriteAllText(files.SettingsPath, """{ "autosaveOnFocusLoss": true }""");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Session.LineStatus.ToggleBookmark(pane.Editor.Document.GetLineByNumber(3).Offset);
				pane.Editor.Document.Insert(0, "-- header\n");

				Assert.AreSequenceEqual([3], [.. StoredBookmarks(workbench, workbench.Files.LuaPath)]);

				workbench.Autosave.HandleFocusLost();

				await SampleTestHost.WaitUntilAsync(() => !pane.View.IsDirty, "The focus loss did not save the file.");
				await SampleTestHost.WaitUntilAsync(
					() => StoredBookmarks(workbench, workbench.Files.LuaPath).SequenceEqual([4]),
					"The autosave did not store the moved bookmark."
				);
			}
		);
	}

	[TestMethod]
	public async Task OpeningATab_WritesNothingToTheBookmarkStore()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string path = Path.Combine(directory.Path, "lib", "util.lua");

				// A stored number past the end of the file, as a change of branch leaves it: the restore drops it from the tracker.
				Assert.IsTrue(new BookmarkWorkspaceStore(workbench.Files.State).TrySave(DocumentUri.FromLocalPath(path), [2, 500]));

				await workbench.Tabs.OpenAsync(path);

				Assert.AreSequenceEqual([2, 500], [.. StoredBookmarks(workbench, path)]);
			}
		);
	}

	[TestMethod]
	public async Task RenameEntry_OfAnOpenFile_MovesItsBookmarksAndTheTabSavesUnderTheNewName()
	{
		using var directory = new TemporaryFolder("sample-");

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
		using var directory = new TemporaryFolder("sample-");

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
		using var directory = new TemporaryFolder("sample-");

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
		using var directory = new TemporaryFolder("sample-");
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
			TemporaryFolder.DeleteBestEffort(trash);
		}
	}

	[TestMethod]
	public async Task DeleteEntry_OfAFolder_ClearsTheBookmarksOfTheFilesItRemoved_AndKeepsTheOthers()
	{
		using var directory = new TemporaryFolder("sample-");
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
			TemporaryFolder.DeleteBestEffort(trash);
		}
	}

	[TestMethod]
	public async Task TheOpenTabs_AreRememberedInTheirOrderAndComeBackWithTheActiveTabActive()
	{
		using var directory = new TemporaryFolder("sample-");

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
		using var directory = new TemporaryFolder("sample-");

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
		using var directory = new TemporaryFolder("sample-");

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
	public async Task Restore_PinsTheTabsThatWerePinned_AndKeepsThemFirst()
	{
		using var directory = new TemporaryFolder("sample-");

		string readme = Path.Combine(directory.Path, "README.md");
		string util = Path.Combine(directory.Path, "lib", "util.lua");

		_ = new SampleFiles(directory.Path);
		WriteTabsState(directory, """{ "version": 1, "tabs": ["lib/util.lua", "README.md"], "active": "README.md", "pinned": ["lib/util.lua"] }""");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.AreSequenceEqual([util, readme], [.. workbench.Tabs.OrderedPanes.Select(pane => pane.FilePath)]);
				Assert.IsTrue(workbench.Tabs.TabOf(workbench.Tabs.Panes.Find(util)!)!.IsPinned);
				Assert.IsFalse(workbench.Tabs.TabOf(workbench.Tabs.Panes.Find(readme)!)!.IsPinned);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task APinnedTab_IsRemembered_InTheOrderOfTheStrip()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane readme = await workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "README.md"));
				SamplePane util = await workbench.Tabs.OpenAsync(Path.Combine(directory.Path, "lib", "util.lua"));

				workbench.Tabs.Layout.Pin(workbench.Tabs.TabOf(util)!);

				await SampleTestHost.WaitUntilAsync(
					() => PinnedKeysOf(ReadTabsState(workbench)) is ["lib/util.lua"],
					"The pinned tab was not written."
				);

				// The pinned tab leads the strip, so it leads the remembered tabs too.
				string[] keys = TabKeysOf(ReadTabsState(workbench));

				Assert.AreEqual("lib/util.lua", keys[0]);
				Assert.AreEqual("README.md", keys[^1]);
				Assert.AreSame(readme, workbench.Tabs.Panes.Find(readme.FilePath));
			}
		);
	}

	[TestMethod]
	public async Task Restore_WhenTheActiveFileIsGone_ActivatesTheFirstRestoredTab()
	{
		using var directory = new TemporaryFolder("sample-");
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
		using var directory = new TemporaryFolder("sample-");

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
		using var directory = new TemporaryFolder("sample-");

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
		using var directory = new TemporaryFolder("sample-");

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
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.LuaPane().Session.LineStatus.ToggleBookmark(0);

				Assert.IsTrue(File.Exists(StateFileOf(workbench, BookmarksFileName)));
				Assert.DoesNotContain(SampleFiles.StateFolderName, workbench.Explorer.Source.GetRoots().Select(item => item.Name));

				// The bookmark file holds the word "documents", and the search reads every file of the folder but the state folder.
				LocationsReading reading = await workbench.FindAndReplace.FindInFilesAsync(
					new FindInFilesArguments(new SampleSearchOptions("documents"))
				);

				Assert.IsFalse(reading.Locations.Any(location => workbench.Files.IsInStateFolder(location.Path)));
			}
		);
	}

	[TestMethod]
	public void IsInStateFolder_IsTrueBelowTheStateFolderOnly()
	{
		using var directory = new TemporaryFolder("sample-");
		var files = new SampleFiles(directory.Path);

		Assert.IsTrue(files.IsInStateFolder(Path.Combine(directory.Path, SampleFiles.StateFolderName, "tabs.json")));
		Assert.IsTrue(files.IsInStateFolder(Path.Combine(directory.Path, SampleFiles.StateFolderName)));
		Assert.IsFalse(files.IsInStateFolder(Path.Combine(directory.Path, SampleFiles.StateFolderName + "2", "tabs.json")));
		Assert.IsFalse(files.IsInStateFolder(files.LuaPath));
		Assert.IsFalse(files.IsInStateFolder("not a full path"));
	}

	private static string[] TabKeysOf(string state) => ReadKeys(state, "tabs");

	private static string[] PinnedKeysOf(string state) => ReadKeys(state, "pinned");

	// A write in progress leaves text that is no JSON yet, which reads as no keys.
	private static string[] ReadKeys(string state, string property)
	{
		try
		{
			using var document = JsonDocument.Parse(state);

			return document.RootElement.TryGetProperty(property, out JsonElement keys) && keys.ValueKind == JsonValueKind.Array
				? [.. keys.EnumerateArray().Select(key => key.GetString() ?? string.Empty)]
				: [];
		}
		catch (JsonException)
		{
			return [];
		}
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
