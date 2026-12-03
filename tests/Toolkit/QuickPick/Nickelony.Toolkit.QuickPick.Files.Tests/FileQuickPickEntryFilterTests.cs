using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.FileWatching;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.Toolkit.QuickPick.Files.Tests;

/// <summary>
/// Covers how the file list honors the entry filter of the host: the walk, the reports of a watcher and a change
/// of the filter.
/// </summary>
[TestClass]
public sealed class FileQuickPickEntryFilterTests
{
	private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(10);

	private static async Task<string[]> LabelsAsync(FileQuickPickProvider provider)
	{
		IReadOnlyList<QuickPickItem> items = await provider.GetItemsAsync(new QuickPickRequest(string.Empty, []), CancellationToken.None);
		return [.. items.Select(item => item.Label).Order(StringComparer.Ordinal)];
	}

	// The script explorer of an IDE: the files of one language and no folder that ends in Scripts/Engine.
	private static FileTreeEntryFilter CreateScriptFilter()
	{
		var scripts = new PathGlobFilter(["*.lua"], FileListTestHost.PathComparison);

		return new FileTreeEntryFilter(
			(entry, relativePath) =>
			{
				bool isShown = entry.IsDirectory ? !relativePath.EndsWith("Scripts/Engine", StringComparison.Ordinal) : scripts.Matches(relativePath);
				return isShown ? FileTreeEntryVisibility.Shown : FileTreeEntryVisibility.Hidden;
			}
		);
	}

	[TestMethod]
	public async Task TheList_HoldsOnlyTheFilesTheFilterShows()
	{
		using var host = new FileListTestHost();

		host.Write("a.cs");
		host.Write("Scripts/main.lua");
		host.Write("Scripts/Engine/core.lua");
		host.Write("Scripts/notes.md");

		using FileQuickPickProvider provider = host.CreateProvider(options: new FileQuickPickOptions { EntryFilter = CreateScriptFilter() });

		Assert.AreSequenceEqual(["main.lua"], await LabelsAsync(provider));
	}

	[TestMethod]
	public async Task TheList_LeavesOutADimmedFileAndEverythingBelowADimmedFolder()
	{
		using var host = new FileListTestHost();

		host.Write("a.cs");
		host.Write("a.bak");
		host.Write("ignored/b.cs");

		var filter = new FileTreeEntryFilter(
			(entry, _) => entry.Name is "a.bak" or "ignored" ? FileTreeEntryVisibility.Dimmed : FileTreeEntryVisibility.Shown
		);

		using FileQuickPickProvider provider = host.CreateProvider(options: new FileQuickPickOptions { EntryFilter = filter });

		Assert.AreSequenceEqual(["a.cs"], await LabelsAsync(provider));
	}

	[TestMethod]
	public async Task Invalidate_WalksTheRootsAgainAndRaisesFilesChanged()
	{
		using var host = new FileListTestHost();

		host.Write("a.cs");
		host.Write("notes.md");

		bool hidesNotes = true;

		var filter = new FileTreeEntryFilter(
			(entry, _) => hidesNotes && entry.Name == "notes.md" ? FileTreeEntryVisibility.Hidden : FileTreeEntryVisibility.Shown
		);

		using FileQuickPickProvider provider = host.CreateProvider(options: new FileQuickPickOptions { EntryFilter = filter });
		using var changed = new ManualResetEventSlim();

		provider.FilesChanged += (_, _) => changed.Set();

		Assert.AreSequenceEqual(["a.cs"], await LabelsAsync(provider));

		hidesNotes = false;
		filter.Invalidate();

		Assert.IsTrue(changed.Wait(s_wait));
		Assert.AreSequenceEqual(["a.cs", "notes.md"], await LabelsAsync(provider));
	}

	[TestMethod]
	public async Task Invalidate_BeforeTheFirstQuery_StartsNoWalk()
	{
		using var host = new FileListTestHost();

		host.Write("a.cs");

		var filter = new FileTreeEntryFilter((_, _) => FileTreeEntryVisibility.Shown);

		using FileQuickPickProvider provider = host.CreateProvider(options: new FileQuickPickOptions { EntryFilter = filter });

		filter.Invalidate();

		await Task.Delay(TestPolling.AbsenceWindow);

		// The watchers start with the first walk, so a walk that nothing asked for left none.
		Assert.IsEmpty(host.Watchers.CreationsFor(host.Root));
		Assert.IsEmpty(host.Faults);
	}

	[TestMethod]
	public async Task Invalidate_AfterTheTrackerWasDisposed_ReachesNoWalk()
	{
		using var host = new FileListTestHost();

		host.Write("a.cs");

		var filter = new FileTreeEntryFilter((_, _) => FileTreeEntryVisibility.Shown);

		host.EntryFilter = filter;

		FileListTracker tracker = host.CreateTracker();

		await tracker.EnsureStartedAsync(CancellationToken.None);

		tracker.Dispose();
		filter.Invalidate();

		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.AreEqual(1, tracker.WalkCount);
	}

	[TestMethod]
	public async Task DeliverAsync_ACreatedFileThatTheFilterHides_IsNotListed()
	{
		using var host = new FileListTestHost();

		host.Write("a.lua");

		host.EntryFilter = CreateScriptFilter();

		FileListTracker tracker = host.CreateTracker();

		await tracker.EnsureStartedAsync(CancellationToken.None);

		string hidden = host.Write("b.md");
		string shown = host.Write("c.lua");

		await host.DeliverAsync(new FileChange(hidden, FileChangeKind.Created), new FileChange(shown, FileChangeKind.Created));

		Assert.AreSequenceEqual(
			new[] { host.PathOf("a.lua"), shown }.Order(StringComparer.Ordinal),
			FileListTestHost.PathsOf(tracker).Order(StringComparer.Ordinal)
		);
	}

	[TestMethod]
	public async Task DeliverAsync_ACreatedFileInAHiddenFolder_IsNotListed()
	{
		using var host = new FileListTestHost();

		host.Write("Scripts/a.lua");

		host.EntryFilter = CreateScriptFilter();

		FileListTracker tracker = host.CreateTracker();

		await tracker.EnsureStartedAsync(CancellationToken.None);

		string inEngine = host.Write("Scripts/Engine/x.lua");
		string beside = host.Write("Scripts/b.lua");

		await host.DeliverAsync(new FileChange(inEngine, FileChangeKind.Created), new FileChange(beside, FileChangeKind.Created));

		Assert.AreSequenceEqual(
			new[] { host.PathOf("Scripts/a.lua"), beside }.Order(StringComparer.Ordinal),
			FileListTestHost.PathsOf(tracker).Order(StringComparer.Ordinal)
		);
	}

	[TestMethod]
	public async Task DeliverAsync_ACreatedFolder_ListsOnlyTheFilesTheFilterShows()
	{
		using var host = new FileListTestHost();

		host.Write("a.lua");

		host.EntryFilter = CreateScriptFilter();

		FileListTracker tracker = host.CreateTracker();

		await tracker.EnsureStartedAsync(CancellationToken.None);

		host.Write("lib/one.lua");
		host.Write("lib/two.md");

		await host.DeliverAsync(new FileChange(host.PathOf("lib"), FileChangeKind.Created));

		Assert.AreSequenceEqual(
			new[] { host.PathOf("a.lua"), host.PathOf("lib/one.lua") }.Order(StringComparer.Ordinal),
			FileListTestHost.PathsOf(tracker).Order(StringComparer.Ordinal)
		);
	}
}
