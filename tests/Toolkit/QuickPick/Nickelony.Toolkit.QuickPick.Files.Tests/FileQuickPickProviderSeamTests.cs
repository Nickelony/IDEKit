using Microsoft.Extensions.Logging;
using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.FileWatching;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.Toolkit.QuickPick.Files.Tests;

/// <summary>
/// Covers the options of the files mode that bring a host in: the <c>.gitignore</c> files, the recently opened paths of
/// the host, the logger of the watchers and the file system with its watcher.
/// </summary>
[TestClass]
public sealed class FileQuickPickProviderSeamTests
{
	private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(10);

	private static async Task<IReadOnlyList<QuickPickItem>> ItemsAsync(FileQuickPickProvider provider, params string[] recentKeys) =>
		await provider.GetItemsAsync(new QuickPickRequest(string.Empty, recentKeys), CancellationToken.None);

	private static string[] RelativePathsOf(IEnumerable<QuickPickItem> items, string root) =>
		[.. items.Select(item => Path.GetRelativePath(root, item.Key).Replace('\\', '/')).Order(StringComparer.Ordinal)];

	private static void WriteRepository(FileListTestHost host)
	{
		host.Write(".gitignore", "node_modules/\n*.log\n!keep.log\n/build\n");
		host.Write("node_modules/pkg/index.js");
		host.Write("build/out.dll");
		host.Write("a.cs");
		host.Write("b.log");
		host.Write("keep.log");
		host.Write("sub/.gitignore", "gen/\n");
		host.Write("sub/gen/g.cs");
		host.Write("sub/s.cs");
	}

	[TestMethod]
	public async Task HonorGitIgnore_TheRootAndANestedFile_KeepTheIgnoredFilesOutAfterTheWalkAndAfterAReport()
	{
		using var host = new FileListTestHost();

		WriteRepository(host);

		using FileQuickPickProvider provider = host.CreateProvider(options: new FileQuickPickOptions { HonorGitIgnore = true });

		Assert.AreSequenceEqual(
			[".gitignore", "a.cs", "keep.log", "sub/.gitignore", "sub/s.cs"],
			RelativePathsOf(await ItemsAsync(provider), host.Root)
		);

		string[] created =
		[
			host.Write("c.cs"),
			host.Write("new.log"),
			host.Write("node_modules/more.js"),
			host.Write("sub/gen/more.cs"),
			host.Write("sub/t.cs"),
		];

		await host.DeliverAsync([.. created.Select(path => new FileChange(path, FileChangeKind.Created))]);

		Assert.AreSequenceEqual(
			[".gitignore", "a.cs", "c.cs", "keep.log", "sub/.gitignore", "sub/s.cs", "sub/t.cs"],
			RelativePathsOf(await ItemsAsync(provider), host.Root)
		);
	}

	[TestMethod]
	public async Task HonorGitIgnore_AFolderCreatedWithIgnoredFilesInside_ListsOnlyTheOthers()
	{
		using var host = new FileListTestHost();

		WriteRepository(host);

		using FileQuickPickProvider provider = host.CreateProvider(options: new FileQuickPickOptions { HonorGitIgnore = true });

		await ItemsAsync(provider);

		host.Write("pkg/a.cs");
		host.Write("pkg/b.log");
		host.Write("pkg/node_modules/x.js");

		await host.DeliverAsync(new FileChange(host.PathOf("pkg"), FileChangeKind.Created));

		Assert.AreSequenceEqual(
			["pkg/a.cs"],
			RelativePathsOf((await ItemsAsync(provider)).Where(item => item.Key.Contains("pkg", StringComparison.Ordinal)), host.Root)
		);
	}

	[TestMethod]
	public async Task HonorGitIgnore_Off_ListsTheIgnoredFiles()
	{
		using var host = new FileListTestHost();

		WriteRepository(host);

		using FileQuickPickProvider provider = host.CreateProvider();

		string[] paths = RelativePathsOf(await ItemsAsync(provider), host.Root);

		Assert.Contains("node_modules/pkg/index.js", paths);
		Assert.Contains("b.log", paths);
		Assert.Contains("build/out.dll", paths);
		Assert.Contains("sub/gen/g.cs", paths);
	}

	[TestMethod]
	public async Task HonorGitIgnore_AGitIgnoreThatChanges_BuildsTheListAgain()
	{
		using var host = new FileListTestHost();

		WriteRepository(host);

		host.HonorsGitIgnore = true;

		FileListTracker tracker = host.CreateTracker();

		await tracker.EnsureStartedAsync(CancellationToken.None);

		Assert.Contains(host.PathOf("a.cs"), FileListTestHost.PathsOf(tracker));

		string gitIgnore = host.Write(".gitignore", "*.cs\n");

		await host.DeliverAsync(new FileChange(gitIgnore, FileChangeKind.Changed));
		await TestPolling.UntilAsync(() => tracker.WalkCount == 2, s_wait);

		Assert.DoesNotContain(host.PathOf("a.cs"), FileListTestHost.PathsOf(tracker));
		Assert.Contains(host.PathOf("b.log"), FileListTestHost.PathsOf(tracker));
	}

	[TestMethod]
	public async Task HonorGitIgnore_ManyGitIgnoreReportsWhileAWalkHandsOverItsList_BuildTheListAgainOnce()
	{
		using var host = new FileListTestHost();
		using var handling = new ManualResetEventSlim();
		using var release = new ManualResetEventSlim();

		WriteRepository(host);

		host.HonorsGitIgnore = true;

		FileListTracker tracker = host.CreateTracker();

		await tracker.EnsureStartedAsync(CancellationToken.None);

		int raised = 0;

		// The first rebuild holds the walk lock while the handler of Changed waits, with no walk pending, so every report that arrives meanwhile
		// finds the lock taken.
		tracker.Changed += (_, _) =>
		{
			if (Interlocked.Increment(ref raised) != 1)
				return;

			handling.Set();
			release.Wait(s_wait);
		};

		string gitIgnore = host.Write(".gitignore", "*.cs" + Environment.NewLine);

		await host.DeliverAsync(new FileChange(gitIgnore, FileChangeKind.Changed));

		Assert.IsTrue(await Task.Run(() => handling.Wait(s_wait)));

		for (int report = 0; report < 5; report++)
			await host.DeliverAsync(new FileChange(gitIgnore, FileChangeKind.Changed));

		release.Set();

		await TestPolling.UntilAsync(() => tracker.WalkCount >= 3, s_wait);

		Assert.IsFalse(await TestPolling.ForConditionAsync(() => tracker.WalkCount > 3, TestPolling.AbsenceWindow), "The reports share one rebuild.");
	}

	[TestMethod]
	public async Task GetRecentlyOpenedPaths_ListsTheHostFilesAfterTheAcceptedOnesNewestFirstAndDropsADeletedOne()
	{
		using var host = new FileListTestHost();

		string[] files = [host.Write("a.txt"), host.Write("b.txt"), host.Write("c.txt"), host.Write("d.txt")];
		string missing = host.PathOf("gone.txt");

		using FileQuickPickProvider provider = host.CreateProvider(
			options: new FileQuickPickOptions { GetRecentlyOpenedPaths = () => [files[0], files[1], missing] }
		);

		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider, files[2]);

		Assert.AreSequenceEqual([files[2], files[1], files[0]], items.Where(item => item.Group == provider.RecentGroup).Select(item => item.Key));
		Assert.AreSequenceEqual([files[3]], items.Where(item => item.Group != provider.RecentGroup).Select(item => item.Key));
	}

	[TestMethod]
	public async Task GetRecentlyOpenedPaths_NullOrAFailingHook_ListsNothingExtra()
	{
		using var host = new FileListTestHost();

		string path = host.Write("a.txt");

		using FileQuickPickProvider withoutHook = host.CreateProvider();

		using FileQuickPickProvider failing = host.CreateProvider(
			options: new FileQuickPickOptions { GetRecentlyOpenedPaths = () => throw new InvalidOperationException("history") }
		);

		Assert.IsEmpty((await ItemsAsync(withoutHook)).Where(item => item.Group == withoutHook.RecentGroup));
		Assert.IsEmpty((await ItemsAsync(failing)).Where(item => item.Group == failing.RecentGroup));
		Assert.HasCount(1, host.Faults);
		Assert.AreEqual("history", host.Faults[0].Message);
		Assert.AreEqual(path, (await ItemsAsync(withoutHook)).Single().Key);
	}

	[TestMethod]
	public async Task GetRecentlyOpenedPaths_AHostPathThatIsAnOpenDocumentOrAnAcceptedFile_IsListedOnce()
	{
		using var host = new FileListTestHost();

		string path = host.Write("a.txt");

		using FileQuickPickProvider provider = host.CreateProvider(
			listOpenTabs: () => [new OpenTabDescriptor("a.txt", DocumentUri.FromLocalPath(path), false)],
			options: new FileQuickPickOptions { GetRecentlyOpenedPaths = () => [path] }
		);

		Assert.HasCount(1, await ItemsAsync(provider, path));
	}

	[TestMethod]
	public async Task Logger_TheWatchersOfTheDefaultFactory_LogTheirStartAndTheirFailure()
	{
		using var folder = new TemporaryFolder("quickpick-logger-");
		using var logger = new RecordingLogger();

		string missing = Path.Combine(folder.Path, "gone");

		using var provider = new FileQuickPickProvider(
			rootFolderPaths: [folder.Path, missing],
			pathComparison: LocalPathComparisonPolicy.ForCurrentPlatform,
			openFileAsync: (_, _) => Task.CompletedTask,
			logger: logger
		);

		await ItemsAsync(provider);

		await TestPolling.UntilAsync(
			() => logger.Messages.Any(message => message.StartsWith("Started file watcher", StringComparison.Ordinal)),
			s_wait,
			"The watcher of the folder did not log its start."
		);

		Assert.IsTrue(
			logger.Messages.Any(message =>
				message.Contains("does not exist", StringComparison.Ordinal) && message.Contains("gone", StringComparison.Ordinal)
			)
		);
	}

	[TestMethod]
	public async Task Logger_Null_LeavesTheProviderWorking()
	{
		using var folder = new TemporaryFolder("quickpick-nologger-");

		File.WriteAllText(Path.Combine(folder.Path, "a.txt"), "text");

		using var provider = new FileQuickPickProvider(
			[folder.Path],
			LocalPathComparisonPolicy.ForCurrentPlatform,
			openFileAsync: (_, _) => Task.CompletedTask
		);

		Assert.HasCount(1, await ItemsAsync(provider));
	}

	[TestMethod]
	public async Task FileSystem_AnInMemoryTreeWithItsOwnWatcher_IsListedFollowedAndOpened()
	{
		using var host = new FileListTestHost();

		var tree = new FakeFileTree(LocalPath.Normalize(Path.Combine(Path.GetTempPath(), "quickpick-memory-root")));
		var opened = new List<FileOpenRequest>();

		tree.AddFile("a.txt");
		tree.AddFile("sub/b.txt");

		using var provider = new FileQuickPickProvider(
			rootFolderPaths: [tree.Root],
			pathComparison: FileListTestHost.PathComparison,

			openFileAsync: (request, _) =>
			{
				opened.Add(request);
				return Task.CompletedTask;
			},

			options: new FileQuickPickOptions { FileSystem = tree, CreateWatcher = host.Watchers.Factory }
		);

		Assert.AreSequenceEqual(["a.txt", "sub/b.txt"], RelativePathsOf(await ItemsAsync(provider), tree.Root));

		string created = tree.AddFile("sub/c.txt");
		string removed = tree.PathOf("a.txt");

		tree.RemoveFile("a.txt");

		await host.DeliverAsync(tree.Root, new FileChange(created, FileChangeKind.Created), new FileChange(removed, FileChangeKind.Deleted));

		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider);

		Assert.AreSequenceEqual(["sub/b.txt", "sub/c.txt"], RelativePathsOf(items, tree.Root));

		await provider.AcceptAsync(new QuickPickAcceptRequest(items.Single(item => item.Label == "c.txt"), "c.txt:3"));

		Assert.AreEqual(new FileOpenRequest(created, new LineColumnQuery(3, null)), opened.Single());
		Assert.IsEmpty(host.Faults);
	}

	[TestMethod]
	public void Options_TheSeams_DefaultToNothing()
	{
		FileQuickPickOptions options = FileQuickPickOptions.Default;

		Assert.IsFalse(options.HonorGitIgnore);
		Assert.IsNull(options.GetRecentlyOpenedPaths);
		Assert.IsNull(options.FileSystem);
		Assert.IsNull(options.CreateWatcher);
	}
}
