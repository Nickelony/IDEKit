namespace Nickelony.Toolkit.TreeList.Files.Tests;

/// <summary>
/// Covers what the entry filter of the host shows, dims and hides in a file tree, and how a change of the filter
/// reloads the open tree.
/// </summary>
[TestClass]
public sealed class FileTreeSourceEntryFilterTests
{
	private static readonly FileTreeSourceOptions s_flat = FileTreeSourceOptions.Default with { CompactFolders = false };

	// The script explorer of TombIDE: the files of one language, and no folder that ends in Scripts/Engine.
	private static FileTreeEntryFilter CreateScriptFilter(params string[] patterns)
	{
		var scripts = new PathGlobFilter(patterns, LocalPathComparisonPolicy.CaseInsensitive);

		return new FileTreeEntryFilter(
			(entry, relativePath) =>
			{
				bool isShown = entry.IsDirectory
					? !relativePath.EndsWith("Scripts/Engine", StringComparison.OrdinalIgnoreCase)
					: scripts.Matches(relativePath);

				return isShown ? FileTreeEntryVisibility.Shown : FileTreeEntryVisibility.Hidden;
			}
		);
	}

	private static FileTreeSourceOptions With(FileTreeEntryFilter filter) => s_flat with { EntryFilter = filter };

	[TestMethod]
	public async Task AnIncludeOnlyFilterOfAScriptExplorer_ShowsOnlyTheScriptFilesAndLeavesOutTheEngineFolder()
	{
		using FileTreeTestHost host = new(With(CreateScriptFilter("*.lua", "*.txt")));

		_ = host.Tree.AddFile("main.lua");
		_ = host.Tree.AddFile("notes.md");
		_ = host.Tree.AddFile("readme.txt");
		_ = host.Tree.AddFile("Scripts/Engine/core.lua");
		_ = host.Tree.AddFile("Scripts/Level/level1.lua");
		_ = host.Tree.AddFile("Scripts/Level/level1.png");

		host.Source.Refresh();

		await host.WaitForRowsAsync("Scripts", "main.lua", "readme.txt");
		await host.Controller.ExpandAsync(host.Tree.PathOf("Scripts"));
		await host.WaitForRowsAsync("Scripts", "Level", "main.lua", "readme.txt");
		await host.Controller.ExpandAsync(host.Tree.PathOf("Scripts/Level"));
		await host.WaitForRowsAsync("Scripts", "Level", "level1.lua", "main.lua", "readme.txt");

		Assert.IsEmpty(host.Faults);
	}

	[TestMethod]
	public async Task AHiddenFolder_IsNeverReadAndItsFilesAreNotFound()
	{
		using FileTreeTestHost host = new(With(CreateScriptFilter("*.lua")));

		_ = host.Tree.AddFile("Scripts/Engine/core.lua");
		_ = host.Tree.AddFile("Scripts/main.lua");

		host.Source.Refresh();

		await host.Controller.ExpandAsync(host.Tree.PathOf("Scripts"));
		await host.WaitForRowsAsync("Scripts", "main.lua");

		var query = new TreeListFilterQuery("core", TreeListFilterMode.Substring);
		int reads = host.Tree.ReadCount;

		Assert.IsEmpty(await host.Source.FindMatchesAsync(query, CancellationToken.None));

		// The index reads the root and Scripts, and never Engine.
		Assert.AreEqual(reads + 2, host.Tree.ReadCount);
	}

	[TestMethod]
	public async Task ADimmedEntryShowsMarked_AndSoDoesEverythingBelowADimmedFolder()
	{
		var filter = new FileTreeEntryFilter(
			(entry, _) => entry.Name is "old.bak" or "ignored" ? FileTreeEntryVisibility.Dimmed : FileTreeEntryVisibility.Shown
		);

		using FileTreeTestHost host = new(With(filter));

		_ = host.Tree.AddFile("a.cs");
		_ = host.Tree.AddFile("old.bak");
		_ = host.Tree.AddFile("ignored/inner/b.cs");

		host.Source.Refresh();

		await host.Controller.ExpandAsync(host.Tree.PathOf("ignored"));
		await host.Controller.ExpandAsync(host.Tree.PathOf("ignored/inner"));
		await host.WaitForRowsAsync("ignored", "inner", "b.cs", "a.cs", "old.bak");

		TreeListRow[] rows = [.. host.Controller.GetRows(0, host.Controller.RowCount)];

		Assert.AreSequenceEqual([true, true, true, false, true], rows.Select(row => row.Decoration?.Kind == TreeListDecorationKind.Dimmed));
	}

	[TestMethod]
	public async Task AChangeOfTheFilter_KeepsTheExpandStateTheSelectionAndTheCurrentRowOfTheRowsThatStay()
	{
		bool showsAll = false;

		var filter = new FileTreeEntryFilter(
			(entry, _) =>
				entry.Name.EndsWith(".md", StringComparison.Ordinal) && !Volatile.Read(ref showsAll)
					? FileTreeEntryVisibility.Hidden
					: FileTreeEntryVisibility.Shown
		);

		using FileTreeTestHost host = new(With(filter));

		_ = host.Tree.AddFile("src/core/a.cs");
		_ = host.Tree.AddFile("src/core/a.md");
		_ = host.Tree.AddFile("src/b.cs");
		_ = host.Tree.AddFile("docs/readme.md");
		_ = host.Tree.AddFile("top.cs");

		host.Source.Refresh();

		await host.Controller.ExpandAsync(host.Tree.PathOf("src"));
		await host.Controller.ExpandAsync(host.Tree.PathOf("src/core"));
		await host.WaitForRowsAsync("docs", "src", "core", "a.cs", "b.cs", "top.cs");

		string selected = host.Tree.PathOf("src/core/a.cs");

		host.Controller.SelectKeys([selected]);

		Volatile.Write(ref showsAll, true);
		filter.Invalidate();

		await host.WaitForRowsAsync("docs", "src", "core", "a.cs", "a.md", "b.cs", "top.cs");

		Assert.AreSequenceEqual([selected], [.. host.Controller.SelectedKeys]);
		Assert.AreEqual(selected, host.Controller.GetRowSnapshot(host.Controller.CurrentRowIndex)?.Key);

		Volatile.Write(ref showsAll, false);
		filter.Invalidate();

		await host.WaitForRowsAsync("docs", "src", "core", "a.cs", "b.cs", "top.cs");

		Assert.AreSequenceEqual([selected], [.. host.Controller.SelectedKeys]);
		Assert.IsEmpty(host.Faults);
	}

	[TestMethod]
	public async Task ASelectedRowThatTheFilterHides_LeavesTheSelection()
	{
		bool hidesNotes = false;

		var filter = new FileTreeEntryFilter(
			(entry, _) => entry.Name == "notes.txt" && Volatile.Read(ref hidesNotes) ? FileTreeEntryVisibility.Hidden : FileTreeEntryVisibility.Shown
		);

		using FileTreeTestHost host = new(With(filter));

		_ = host.Tree.AddFile("a.txt");
		_ = host.Tree.AddFile("notes.txt");

		host.Source.Refresh();

		await host.WaitForRowsAsync("a.txt", "notes.txt");

		host.Controller.SelectKeys([host.Tree.PathOf("notes.txt")]);

		Volatile.Write(ref hidesNotes, true);
		filter.Invalidate();

		await host.WaitForRowsAsync("a.txt");

		Assert.IsEmpty(host.Controller.SelectedKeys);
	}

	[TestMethod]
	public async Task AFolderThatTheFilterHidesAndShowsAgain_ExpandsAgainWithTheFoldersItHeldOpen()
	{
		bool hidesSrc = false;

		var filter = new FileTreeEntryFilter(
			(entry, _) => entry.Name == "src" && Volatile.Read(ref hidesSrc) ? FileTreeEntryVisibility.Hidden : FileTreeEntryVisibility.Shown
		);

		using FileTreeTestHost host = new(With(filter));

		_ = host.Tree.AddFile("src/core/a.cs");
		_ = host.Tree.AddFile("top.cs");

		host.Source.Refresh();

		await host.Controller.ExpandAsync(host.Tree.PathOf("src"));
		await host.Controller.ExpandAsync(host.Tree.PathOf("src/core"));
		await host.WaitForRowsAsync("src", "core", "a.cs", "top.cs");

		Volatile.Write(ref hidesSrc, true);
		filter.Invalidate();

		await host.WaitForRowsAsync("top.cs");

		Volatile.Write(ref hidesSrc, false);
		filter.Invalidate();

		await host.WaitForRowsAsync("src", "core", "a.cs", "top.cs");
	}

	[TestMethod]
	public async Task AChangeOfTheFilter_ReadsTheTopLevelAndTheOpenFoldersOnly()
	{
		var filter = new FileTreeEntryFilter((_, _) => FileTreeEntryVisibility.Shown);

		using FileTreeTestHost host = new(With(filter));

		_ = host.Tree.AddFile("open/a.cs");
		_ = host.Tree.AddFile("closed/b.cs");
		_ = host.Tree.AddFile("closed/deeper/c.cs");

		host.Source.Refresh();

		await host.Controller.ExpandAsync(host.Tree.PathOf("open"));
		await host.WaitForRowsAsync("closed", "open", "a.cs");

		int reads = host.Tree.ReadCount;

		filter.Invalidate();

		await TestPolling.UntilAsync(() => host.Tree.ReadCount >= reads + 2, TestPolling.DefaultTimeout);
		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.AreEqual(reads + 2, host.Tree.ReadCount);
	}

	[TestMethod]
	public async Task AChangeOfTheFilter_MakesTheFilterOnTypeFindWhatTheNewAnswersShow()
	{
		bool hidesNotes = true;

		var filter = new FileTreeEntryFilter(
			(entry, _) => entry.Name == "notes.txt" && Volatile.Read(ref hidesNotes) ? FileTreeEntryVisibility.Hidden : FileTreeEntryVisibility.Shown
		);

		using FileTreeTestHost host = new(With(filter));

		_ = host.Tree.AddFile("src/notes.txt");

		host.Source.Refresh();

		var query = new TreeListFilterQuery("notes", TreeListFilterMode.Substring);

		Assert.IsEmpty(await host.Source.FindMatchesAsync(query, CancellationToken.None));

		Volatile.Write(ref hidesNotes, false);
		filter.Invalidate();

		Assert.HasCount(1, await host.Source.FindMatchesAsync(query, CancellationToken.None));
	}

	[TestMethod]
	public async Task ADisposedSource_NoLongerReactsToTheFilter()
	{
		var filter = new FileTreeEntryFilter((_, _) => FileTreeEntryVisibility.Shown);
		FakeWritableFileTree tree = new(TestPaths.Root, ignoreCase: true);

		_ = tree.AddFile("a.cs");

		FileTreeSource source = new(tree.Root, tree, With(filter));
		int raised = 0;

		source.ItemsChanged += (_, _) => raised++;

		filter.Invalidate();

		Assert.AreEqual(1, raised);

		source.Dispose();
		filter.Invalidate();

		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public async Task TheFilter_JudgesTheEntriesAfterTheGlobsAndTheNestingReadsWhatIsLeft()
	{
		var nesting = new FileNestingPolicy(FileNestingPolicy.DefaultRules, LocalPathComparisonPolicy.CaseInsensitive);

		var filter = new FileTreeEntryFilter(
			(entry, _) => entry.Name == "Counter.razor.cs" ? FileTreeEntryVisibility.Hidden : FileTreeEntryVisibility.Shown
		);

		FileTreeSourceOptions options = s_flat with
		{
			EntryFilter = filter,
			Nesting = nesting,
			ExcludeGlobs = ["*.tmp"],
			PathComparison = LocalPathComparisonPolicy.CaseInsensitive,
		};

		using FileTreeTestHost host = new(options, nesting: nesting);

		_ = host.Tree.AddFile("Counter.razor");
		_ = host.Tree.AddFile("Counter.razor.cs");
		_ = host.Tree.AddFile("Counter.razor.css");
		_ = host.Tree.AddFile("scratch.tmp");

		host.Source.Refresh();

		await host.WaitForRowsAsync("Counter.razor");
		await host.Controller.ExpandAsync(host.Tree.PathOf("Counter.razor"));
		await host.WaitForRowsAsync("Counter.razor", "Counter.razor.css");
	}

	[TestMethod]
	public async Task ACompactRow_IsDimmedWhenItsDeepestFolderIs()
	{
		var filter = new FileTreeEntryFilter((entry, _) => entry.Name == "main" ? FileTreeEntryVisibility.Dimmed : FileTreeEntryVisibility.Shown);

		using FileTreeTestHost host = new(FileTreeSourceOptions.Default with { EntryFilter = filter });

		_ = host.Tree.AddFile("src/main/App.cs");
		_ = host.Tree.AddFile("src/main/Util.cs");

		host.Source.Refresh();

		FileTreeItem row = host.Source.GetRoots().Single();

		Assert.AreEqual("main", row.Name);
		Assert.IsTrue(row.IsDimmed);
		Assert.AreEqual(TreeListDecoration.Dimmed, row.Describe().Decoration);

		await host.Controller.ExpandAsync(row.FilePath);
		await host.WaitForRowsAsync("src/main", "App.cs", "Util.cs");

		Assert.IsTrue(
			host.Controller.GetRows(0, host.Controller.RowCount).All(candidate => candidate.Decoration?.Kind == TreeListDecorationKind.Dimmed)
		);
	}
}
