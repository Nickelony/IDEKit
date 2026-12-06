using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.FileWatching;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.Toolkit.QuickPick.Files.Tests;

/// <summary>
/// Covers the files mode of the quick pick: what a row shows, the group of the recently opened
/// files and open documents, the unsaved mark, the accept, and the way it works through a controller with a path query
/// and a refresh.
/// </summary>
[TestClass]
public sealed class FileQuickPickProviderTests
{
	private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(10);

	private static async Task<IReadOnlyList<QuickPickItem>> ItemsAsync(FileQuickPickProvider provider, string query = "", params string[] recentKeys)
	{
		return await provider.GetItemsAsync(new QuickPickRequest(query, recentKeys), CancellationToken.None);
	}

	[TestMethod]
	public void Constructor_NullRootsOrNullOpenCallback_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new FileQuickPickProvider(null!, LocalPathComparisonPolicy.ForCurrentPlatform, (_, _) => Task.CompletedTask)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new FileQuickPickProvider([Path.GetTempPath()], LocalPathComparisonPolicy.ForCurrentPlatform, null!)
		);
	}

	[TestMethod]
	public void Constructor_ARootThatIsNullOrRelative_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new FileQuickPickProvider([null!], LocalPathComparisonPolicy.ForCurrentPlatform, (_, _) => Task.CompletedTask)
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			new FileQuickPickProvider(
				[Path.Combine("relative", "folder")],
				LocalPathComparisonPolicy.ForCurrentPlatform,
				(_, _) => Task.CompletedTask
			)
		);
	}

	[TestMethod]
	public void TheMode_HasNoPrefixAndMatchesPathsAndKeepsRecentFiles()
	{
		using var host = new FileListTestHost();
		using FileQuickPickProvider provider = host.CreateProvider();

		Assert.AreEqual(string.Empty, provider.Prefix);
		Assert.AreEqual(QuickPickFilterMode.Path, provider.FilterMode);
		Assert.AreEqual("recently opened", provider.RecentGroup!.Label);
		Assert.AreEqual(0, provider.RecentGroup.Order);
		Assert.AreEqual("recent", provider.RecentGroup.Id);
	}

	[TestMethod]
	public async Task Texts_FollowTheOptions()
	{
		using var host = new FileListTestHost();
		host.Write("a.txt");

		var options = new FileQuickPickOptions
		{
			Name = "Dateien",
			Placeholder = "Dateiname eingeben",
			EmptyText = "Keine Datei",
			RecentGroupLabel = "zuletzt geoeffnet",
			FileGroupLabel = "Dateien",
		};

		using FileQuickPickProvider provider = host.CreateProvider(options: options);
		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider, "", host.PathOf("a.txt"));

		Assert.AreEqual("Dateien", provider.Name);
		Assert.AreEqual("Dateiname eingeben", provider.Placeholder);
		Assert.AreEqual("Keine Datei", provider.EmptyText);
		Assert.AreEqual("zuletzt geoeffnet", provider.RecentGroup!.Label);
		Assert.AreEqual("zuletzt geoeffnet", items.Single().Group!.Label);
	}

	[TestMethod]
	public async Task Texts_ANullGroupLabelDrawsNoSeparator()
	{
		using var host = new FileListTestHost();
		host.Write("a.txt");

		using FileQuickPickProvider provider = host.CreateProvider(options: new FileQuickPickOptions { FileGroupLabel = null });
		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider);

		Assert.IsNull(items.Single().Group!.Label);
	}

	[TestMethod]
	public async Task GetItemsAsync_ShowsEachFileByNameWithItsFolderBelowTheRoot()
	{
		using var host = new FileListTestHost();
		string path = host.Write("src/lib/util.lua");

		host.Write("readme.md");

		using FileQuickPickProvider provider = host.CreateProvider();

		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider);
		QuickPickItem util = items.Single(item => item.Label == "util.lua");

		Assert.AreEqual(path, util.Key);
		Assert.AreEqual("src/lib", util.Description);
		Assert.IsNull(items.Single(item => item.Label == "readme.md").Description);
		Assert.IsTrue(items.All(item => item.Group is { Id: "files", Label: "file results", Order: 1 }));
		Assert.IsTrue(items.All(item => item.TrailingText is null && item.IsEnabled));
	}

	[TestMethod]
	public async Task GetItemsAsync_RecentKeys_ListTheirFilesFirstInTheOrderOfUse()
	{
		using var host = new FileListTestHost();

		string a = host.Write("a.txt");
		string c = host.Write("c.txt");

		host.Write("b.txt");

		using FileQuickPickProvider provider = host.CreateProvider();
		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider, recentKeys: [c, a]);

		Assert.AreSequenceEqual(["c.txt", "a.txt", "b.txt"], items.Select(item => item.Label));
		Assert.AreSequenceEqual(["recent", "recent", "files"], items.Select(item => item.Group!.Id));
	}

	[TestMethod]
	public async Task GetItemsAsync_ARecentKeyOfAFileThatIsGoneOrExcluded_IsDropped()
	{
		using var host = new FileListTestHost();

		string kept = host.Write("kept.txt");
		string excluded = host.Write("bin/out.dll");
		string deleted = host.Write("deleted.txt");

		File.Delete(deleted);

		using FileQuickPickProvider provider = host.CreateProvider(excludeGlobs: ["bin"]);
		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider, recentKeys: [deleted, excluded, kept, "not a path"]);

		Assert.AreSequenceEqual(["kept.txt"], items.Select(item => item.Label));
		Assert.AreEqual("recent", items[0].Group!.Id);
	}

	[TestMethod]
	public async Task GetItemsAsync_OpenDocuments_FollowTheRecentFilesInTheOrderOfTheHostAndShareTheirGroup()
	{
		using var host = new FileListTestHost();

		string recent = host.Write("recent.txt");
		string first = host.Write("sub/first.txt");
		string second = host.Write("second.txt");

		host.Write("other.txt");

		OpenTabDescriptor[] tabs =
		[
			new("second.txt", DocumentUri.FromLocalPath(second), false),
			new("first.txt", DocumentUri.FromLocalPath(first), false),
		];

		using FileQuickPickProvider provider = host.CreateProvider(listOpenTabs: () => tabs);
		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider, recentKeys: [recent]);

		Assert.AreSequenceEqual(["recent.txt", "second.txt", "first.txt", "other.txt"], items.Select(item => item.Label));
		Assert.AreSequenceEqual(["recent", "recent", "recent", "files"], items.Select(item => item.Group!.Id));
		Assert.AreEqual("sub", items[2].Description);
	}

	[TestMethod]
	public async Task GetItemsAsync_ADocumentWithUnsavedChanges_ShowsTheUnsavedText()
	{
		using var host = new FileListTestHost();

		string dirty = host.Write("dirty.txt");
		string clean = host.Write("clean.txt");

		OpenTabDescriptor[] tabs =
		[
			new("dirty.txt", DocumentUri.FromLocalPath(dirty), true),
			new("clean.txt", DocumentUri.FromLocalPath(clean), false),
		];

		using FileQuickPickProvider provider = host.CreateProvider(listOpenTabs: () => tabs);
		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider);

		Assert.AreEqual(FileQuickPickOptions.Default.UnsavedText, items.Single(item => item.Label == "dirty.txt").TrailingText);
		Assert.AreEqual(OpenTabDescriptor.UnsavedIconKey, items.Single(item => item.Label == "dirty.txt").IconKey);
		Assert.IsNull(items.Single(item => item.Label == "clean.txt").IconKey);
		Assert.IsNull(items.Single(item => item.Label == "clean.txt").TrailingText);
	}

	[TestMethod]
	public async Task GetItemsAsync_TheUnsavedTextOfTheOptions_ReplacesTheDefaultAndNullHidesIt()
	{
		using var host = new FileListTestHost();
		string dirty = host.Write("dirty.txt");

		OpenTabDescriptor[] tabs = [new("dirty.txt", DocumentUri.FromLocalPath(dirty), true)];

		using FileQuickPickProvider localized = host.CreateProvider(
			listOpenTabs: () => tabs,
			options: new FileQuickPickOptions { UnsavedText = "ungespeichert" }
		);

		using FileQuickPickProvider hidden = host.CreateProvider(listOpenTabs: () => tabs, options: new FileQuickPickOptions { UnsavedText = null });

		Assert.AreEqual("ungespeichert", (await ItemsAsync(localized)).Single().TrailingText);

		QuickPickItem item = (await ItemsAsync(hidden)).Single();

		Assert.IsNull(item.TrailingText);
		Assert.AreEqual(OpenTabDescriptor.UnsavedIconKey, item.IconKey);
	}

	[TestMethod]
	public async Task GetItemsAsync_AnUnsavedDocumentThatIsNotInTheList_TakesTheUnsavedTextAndTheIconKeyToo()
	{
		using var host = new FileListTestHost();
		using var elsewhere = new TemporaryFolder("quickpick-elsewhere-");

		host.Write("a.txt");

		string outside = Path.Combine(elsewhere.Path, "outside.txt");

		OpenTabDescriptor[] tabs = [new("outside.txt", DocumentUri.FromLocalPath(outside), true)];

		using FileQuickPickProvider localized = host.CreateProvider(
			listOpenTabs: () => tabs,
			options: new FileQuickPickOptions { UnsavedText = "ungespeichert" }
		);

		using FileQuickPickProvider hidden = host.CreateProvider(listOpenTabs: () => tabs, options: new FileQuickPickOptions { UnsavedText = null });

		QuickPickItem shown = (await ItemsAsync(localized)).Single(item => item.Key == outside);
		QuickPickItem plain = (await ItemsAsync(hidden)).Single(item => item.Key == outside);

		Assert.AreEqual("ungespeichert", shown.TrailingText);
		Assert.AreEqual(OpenTabDescriptor.UnsavedIconKey, shown.IconKey);
		Assert.IsNull(plain.TrailingText);
		Assert.AreEqual(OpenTabDescriptor.UnsavedIconKey, plain.IconKey);
	}

	[TestMethod]
	public async Task GetItemsAsync_TheMaxFilesOfTheOptions_BoundsTheList()
	{
		using var host = new FileListTestHost();

		for (int index = 0; index < 5; index++)
			host.Write($"f{index}.txt");

		using FileQuickPickProvider provider = host.CreateProvider(options: new FileQuickPickOptions { MaxFiles = 2 });

		Assert.HasCount(2, await ItemsAsync(provider));
	}

	[TestMethod]
	public async Task GetItemsAsync_TheProviderDisposedWhileAQueryRuns_EndsTheQueryAsCanceled()
	{
		using var host = new FileListTestHost();
		using var started = new ManualResetEventSlim();
		using var release = new ManualResetEventSlim();

		host.Write("a.txt");

		host.Enumerator = (folderPath, root, filter, _, _, token) =>
		{
			started.Set();
			release.Wait(s_wait, token);

			return FileTreeWalker.EnumerateFiles(folderPath, root, filter, cancellationToken: token);
		};

		FileQuickPickProvider provider = host.CreateProvider();
		Task<IReadOnlyList<QuickPickItem>> query = ItemsAsync(provider);

		Assert.IsTrue(await Task.Run(() => started.Wait(s_wait)));

		provider.Dispose();
		release.Set();

		await Assert.ThrowsAsync<OperationCanceledException>(() => query);
	}

	[TestMethod]
	public async Task GetItemsAsync_ADocumentThatIsRecentAndOpen_IsListedOnceWithTheUnsavedText()
	{
		using var host = new FileListTestHost();
		string path = host.Write("both.txt");

		host.Write("other.txt");

		using FileQuickPickProvider provider = host.CreateProvider(listOpenTabs: () =>
			[new OpenTabDescriptor("both.txt", DocumentUri.FromLocalPath(path), true)]
		);

		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider, recentKeys: [path]);

		Assert.AreSequenceEqual(["both.txt", "other.txt"], items.Select(item => item.Label));
		Assert.AreEqual(FileQuickPickOptions.Default.UnsavedText, items[0].TrailingText);
		Assert.AreEqual(OpenTabDescriptor.UnsavedIconKey, items[0].IconKey);
	}

	[TestMethod]
	public async Task GetItemsAsync_ADocumentWithoutAFile_IsNotListed()
	{
		using var host = new FileListTestHost();

		host.Write("a.txt");

		OpenTabDescriptor[] tabs = [new("Untitled-1", DocumentUri.Untitled("Untitled-1"), true)];
		using FileQuickPickProvider provider = host.CreateProvider(listOpenTabs: () => tabs);
		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider);

		Assert.AreSequenceEqual(["a.txt"], items.Select(item => item.Label));
		Assert.AreEqual("files", items[0].Group!.Id);
	}

	[TestMethod]
	public async Task GetItemsAsync_AnOpenDocumentOutsideTheRoots_IsListedByItsOwnPath()
	{
		using var host = new FileListTestHost();
		using var elsewhere = new TemporaryFolder("quickpick-elsewhere-");

		string outside = Path.Combine(elsewhere.Path, "outside.txt");

		host.Write("a.txt");

		OpenTabDescriptor[] tabs = [new("outside.txt", DocumentUri.FromLocalPath(outside), true)];
		using FileQuickPickProvider provider = host.CreateProvider(listOpenTabs: () => tabs);
		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider);

		Assert.AreSequenceEqual(["outside.txt", "a.txt"], items.Select(item => item.Label));
		Assert.AreEqual(outside, items[0].Key);
		Assert.AreEqual(elsewhere.Path, items[0].Description);
		Assert.AreEqual("recent", items[0].Group!.Id);
		Assert.AreEqual(FileQuickPickOptions.Default.UnsavedText, items[0].TrailingText);
		Assert.AreEqual(OpenTabDescriptor.UnsavedIconKey, items[0].IconKey);
	}

	[TestMethod]
	public async Task GetItemsAsync_ADocumentSpelledWithAnotherCase_IsTheSameFileWhenThePolicyIgnoresCase()
	{
		if (!FileListTestHost.PathComparison.IgnoreCase)
			Assert.Inconclusive("The paths of this platform compare by case.");

		using var host = new FileListTestHost();
		string path = host.Write("Sub/File.txt");

		host.Write("other.txt");

		using FileQuickPickProvider provider = host.CreateProvider(listOpenTabs: () =>
			[new OpenTabDescriptor("File.txt", DocumentUri.FromLocalPath(path.ToUpperInvariant()), false)]
		);

		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider);

		Assert.AreSequenceEqual(["File.txt", "other.txt"], items.Select(item => item.Label));
		Assert.AreEqual(path, items[0].Key);
	}

	[TestMethod]
	public async Task GetItemsAsync_ADocumentWithDotSegments_IsTheSameFileAsItsNormalizedPath()
	{
		using var host = new FileListTestHost();
		string path = host.Write("Sub/File.txt");

		host.Write("other.txt");

		string unnormalized = Path.Combine(host.Root, "Sub", "..", "Sub", "File.txt");

		using FileQuickPickProvider provider = host.CreateProvider(listOpenTabs: () =>
			[new OpenTabDescriptor("File.txt", DocumentUri.FromLocalPath(unnormalized), false)]
		);

		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider);

		Assert.AreSequenceEqual(["File.txt", "other.txt"], items.Select(item => item.Label));
		Assert.AreEqual(path, items[0].Key);
		Assert.AreEqual("recent", items[0].Group!.Id);
	}

	[TestMethod]
	public async Task GetItemsAsync_TheCallbackOfTheOpenDocumentsThrows_IsReportedAndTheFilesStillList()
	{
		using var host = new FileListTestHost();

		host.Write("a.txt");

		using FileQuickPickProvider provider = host.CreateProvider(listOpenTabs: () => throw new InvalidOperationException("tabs"));
		IReadOnlyList<QuickPickItem> items = await ItemsAsync(provider);

		Assert.AreSequenceEqual(["a.txt"], items.Select(item => item.Label));
		Assert.AreEqual("tabs", host.Faults.Single().Message);
	}

	[TestMethod]
	public async Task GetItemsAsync_ReadsTheOpenDocumentsOnTheCallingThreadBeforeItAwaits()
	{
		using var host = new FileListTestHost();
		int thread = -1;

		host.Write("a.txt");

		using FileQuickPickProvider provider = host.CreateProvider(listOpenTabs: () =>
		{
			thread = Environment.CurrentManagedThreadId;
			return [];
		});

		Task<IReadOnlyList<QuickPickItem>> pending = provider.GetItemsAsync(new QuickPickRequest(string.Empty, []), CancellationToken.None);

		Assert.AreEqual(Environment.CurrentManagedThreadId, thread);

		await pending;
	}

	[TestMethod]
	public async Task GetItemsAsync_WithoutRecentFilesOrDocuments_ReturnsTheListItself()
	{
		using var host = new FileListTestHost();

		host.Write("a.txt");

		using FileQuickPickProvider provider = host.CreateProvider();

		IReadOnlyList<QuickPickItem> first = await ItemsAsync(provider);
		IReadOnlyList<QuickPickItem> second = await ItemsAsync(provider);

		Assert.AreSame(first, second);
	}

	[TestMethod]
	public async Task AcceptAsync_OpensTheFileThroughTheHostCallbackWithTheTokenOfTheCall()
	{
		using var host = new FileListTestHost();

		string path = host.Write("a.txt");
		FileOpenRequest? opened = null;
		CancellationToken seen = default;

		using var source = new CancellationTokenSource();

		using FileQuickPickProvider provider = host.CreateProvider(
			openFileAsync: (request, token) =>
			{
				opened = request;
				seen = token;

				return Task.CompletedTask;
			}
		);

		QuickPickItem item = (await ItemsAsync(provider)).Single();

		await provider.AcceptAsync(new QuickPickAcceptRequest(item, "a"), source.Token);

		Assert.AreEqual(new FileOpenRequest(path), opened);
		Assert.AreEqual(source.Token, seen);
	}

	[TestMethod]
	public async Task AcceptAsync_OpenToSide_PassesTheFlagToTheHostCallbackAndKeepsThePosition()
	{
		using var host = new FileListTestHost();

		string path = host.Write("a.txt");
		var opened = new List<FileOpenRequest>();

		using FileQuickPickProvider provider = host.CreateProvider(
			openFileAsync: (request, _) =>
			{
				opened.Add(request);
				return Task.CompletedTask;
			}
		);

		QuickPickItem item = (await ItemsAsync(provider)).Single();

		await provider.AcceptAsync(new QuickPickAcceptRequest(item, "a.txt:4") { OpenToSide = true });
		await provider.AcceptAsync(new QuickPickAcceptRequest(item, "a.txt:4"));

		Assert.AreEqual(new FileOpenRequest(path, new LineColumnQuery(4, null)) { OpenToSide = true }, opened[0]);
		Assert.IsTrue(opened[0].OpenToSide);
		Assert.IsFalse(opened[1].OpenToSide);
	}

	[TestMethod]
	[DataRow("a", "a", null, null)]
	[DataRow("", "", null, null)]
	[DataRow("file.cs:12", "file.cs", 12, null)]
	[DataRow("file.cs:12:5", "file.cs", 12, 5)]
	[DataRow("src/file.cs:7", "src/file.cs", 7, null)]
	[DataRow("file.cs: 12 ", "file.cs", 12, null)]
	[DataRow("file.cs:", "file.cs", null, null)]
	[DataRow("file.cs:12:", "file.cs", 12, null)]
	[DataRow("file.cs:x", "file.cs:x", null, null)]
	[DataRow("file.cs:12x", "file.cs:12x", null, null)]
	[DataRow("a:b:12", "a:b", 12, null)]
	[DataRow("c:\\dir\\file.cs", "c:\\dir\\file.cs", null, null)]
	[DataRow("c:\\dir\\file.cs:3", "c:\\dir\\file.cs", 3, null)]
	[DataRow("99999999999:1", "99999999999", 1, null)]
	[DataRow("file.cs:-3", "file.cs", -3, null)]
	[DataRow("file.cs:-3:5", "file.cs", -3, 5)]
	[DataRow("file.cs:12,5", "file.cs", 12, 5)]
	[DataRow("file.cs:12#5", "file.cs", 12, 5)]
	[DataRow("file.cs#12", "file.cs", 12, null)]
	[DataRow("file.cs#12,5", "file.cs", 12, 5)]
	[DataRow("file.cs#12:5", "file.cs", 12, 5)]
	[DataRow("file.cs:12,", "file.cs", 12, null)]
	[DataRow("file.cs#", "file.cs", null, null)]
	[DataRow("file.cs,12", "file.cs,12", null, null)]
	[DataRow("file.cs:+3", "file.cs:+3", null, null)]
	[DataRow("c:\\dir\\file.cs:-1", "c:\\dir\\file.cs", -1, null)]
	public async Task AcceptAsync_ALineAndColumnTypedAfterTheName_ReachTheHostCallbackAndLeaveTheFilterPart(
		string query,
		string expectedFilter,
		int? expectedLine,
		int? expectedColumn
	)
	{
		using var host = new FileListTestHost();

		string path = host.Write("a.txt");
		FileOpenRequest? opened = null;

		using FileQuickPickProvider provider = host.CreateProvider(
			openFileAsync: (request, _) =>
			{
				opened = request;
				return Task.CompletedTask;
			}
		);

		QuickPickItem item = (await ItemsAsync(provider)).Single();

		await provider.AcceptAsync(new QuickPickAcceptRequest(item, query));

		Assert.AreEqual(expectedFilter, provider.GetFilterText(query));

		LineColumnQuery? expectedPosition = expectedLine is { } line ? new LineColumnQuery(line, expectedColumn) : null;

		Assert.AreEqual(new FileOpenRequest(path, expectedPosition), opened);
	}

	[TestMethod]
	public async Task AcceptAsync_ANegativeLine_ReachesTheHostAsTypedAndResolvesFromTheEndOfTheDocument()
	{
		using var host = new FileListTestHost();

		_ = host.Write("a.txt");
		FileOpenRequest? opened = null;

		using FileQuickPickProvider provider = host.CreateProvider(
			openFileAsync: (request, _) =>
			{
				opened = request;
				return Task.CompletedTask;
			}
		);

		QuickPickItem item = (await ItemsAsync(provider)).Single();

		await provider.AcceptAsync(new QuickPickAcceptRequest(item, "a.txt:-1"));

		Assert.AreEqual(-1, opened?.Position?.LineNumber, "The request holds the line as typed, which is not a one-based line.");
		Assert.AreEqual(40, opened?.Position?.ResolveLine(lineCount: 40), "The host resolves it against the document it opens.");
		Assert.AreEqual(1, opened?.Position?.ResolveLine(lineCount: 0));
	}

	[TestMethod]
	public async Task AcceptAsync_ThousandsOfTrailingSeparators_ReadTheNameWithoutDeepRecursion()
	{
		using var host = new FileListTestHost();

		string path = host.Write("a.txt");
		FileOpenRequest? opened = null;

		using FileQuickPickProvider provider = host.CreateProvider(
			openFileAsync: (request, _) =>
			{
				opened = request;
				return Task.CompletedTask;
			}
		);

		QuickPickItem item = (await ItemsAsync(provider)).Single();
		string query = "file.cs" + string.Concat(Enumerable.Repeat(": #", 5_000)) + new string(':', 10_000);

		await provider.AcceptAsync(new QuickPickAcceptRequest(item, query));

		Assert.AreEqual("file.cs", provider.GetFilterText(query));
		Assert.AreEqual(new FileOpenRequest(path), opened);
	}

	[TestMethod]
	public async Task AcceptAsync_ANameWithAColonThenThousandsOfTrailingSeparators_KeepsTheNameAndTakesNoPosition()
	{
		using var host = new FileListTestHost();

		string path = host.Write("a.txt");
		var opened = new List<FileOpenRequest>();

		using FileQuickPickProvider provider = host.CreateProvider(
			openFileAsync: (request, _) =>
			{
				opened.Add(request);
				return Task.CompletedTask;
			}
		);

		QuickPickItem item = (await ItemsAsync(provider)).Single();

		// The colon of the drive letter puts the name through the separator loop, whose tail is no position.
		string[] queries =
		[
			@"C:\dir\a.txt" + new string(':', 10_000),
			@"C:\dir\a.txt" + string.Concat(Enumerable.Repeat(": #", 5_000)) + new string(':', 10_000),
		];

		foreach (string query in queries)
		{
			await provider.AcceptAsync(new QuickPickAcceptRequest(item, query));
			Assert.AreEqual(@"C:\dir\a.txt", provider.GetFilterText(query));
		}

		Assert.AreSequenceEqual([new FileOpenRequest(path), new FileOpenRequest(path)], opened);
	}

	[TestMethod]
	public void OpenRequest_ANullPath_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new FileOpenRequest(null!));

	[TestMethod]
	public async Task GetItemsAsync_AfterDispose_Throws()
	{
		using var host = new FileListTestHost();
		FileQuickPickProvider provider = host.CreateProvider();

		await ItemsAsync(provider);

		provider.Dispose();
		provider.Dispose();

		Assert.IsTrue(((StubFileWatcher)host.Watchers.CreationsFor(host.Root).Single().Watcher!).IsDisposed);
		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => ItemsAsync(provider));
	}

	[TestMethod]
	public async Task FilesChanged_IsRaisedAfterAFileIsCreated()
	{
		using var host = new FileListTestHost();
		int raised = 0;

		using FileQuickPickProvider provider = host.CreateProvider();

		provider.FilesChanged += (sender, _) =>
		{
			Assert.AreSame(provider, sender);
			Interlocked.Increment(ref raised);
		};

		await ItemsAsync(provider);
		await host.DeliverAsync(new FileChange(host.Write("new.txt"), FileChangeKind.Created));

		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public async Task ItemsChanged_IsRaisedWithFilesChanged_AndSurvivesAHandlerThatThrows()
	{
		using var host = new FileListTestHost();
		var order = new List<string>();

		using FileQuickPickProvider provider = host.CreateProvider();

		provider.ItemsChanged += (sender, _) =>
		{
			Assert.AreSame(provider, sender);
			order.Add("items");
		};

		provider.FilesChanged += (_, _) =>
		{
			order.Add("files");
			throw new InvalidOperationException("handler failed");
		};

		await ItemsAsync(provider);
		await host.DeliverAsync(new FileChange(host.Write("new.txt"), FileChangeKind.Created));

		Assert.AreSequenceEqual(["items", "files"], order);
		Assert.AreEqual("handler failed", host.Faults.Single().Message);
	}

	[TestMethod]
	public void ItemsChanged_WhileTheModeIsOpen_RefreshesTheController()
	{
		using var host = new FileListTestHost();

		host.Write("alpha.cs");

		using FileQuickPickProvider provider = host.CreateProvider();
		using var controller = new QuickPickTestHost(provider);

		controller.Open();

		Assert.AreSequenceEqual(["alpha.cs"], controller.Labels);

		// The test thread has a pumped context, so it never awaits; the delivery completes synchronously.
		host.DeliverAsync(new FileChange(host.Write("beta.cs"), FileChangeKind.Created)).GetAwaiter().GetResult();
		controller.Dispatcher.PumpUntil(() => controller.Labels.Count == 2);

		Assert.AreSequenceEqual(["alpha.cs", "beta.cs"], controller.Labels);
	}

	[TestMethod]
	public void Open_TheRecentFilesComeFirstUnderAnyQueryEvenWhenAnotherFileScoresHigher()
	{
		using var host = new FileListTestHost();
		string recent = host.Write("lib/my_alpha_helper.cs");

		host.Write("alpha.cs");
		host.Write("beta.cs");

		using FileQuickPickProvider provider = host.CreateProvider();
		using var controller = new QuickPickTestHost(provider);

		controller.CreateController(recentStore: new StubRecentStore(recent));
		controller.Open();

		Assert.AreSequenceEqual(["--recently opened--", "my_alpha_helper.cs", "--file results--", "alpha.cs", "beta.cs"], controller.RowTexts);

		controller.Type("alpha");

		Assert.AreSequenceEqual(["--recently opened--", "my_alpha_helper.cs", "--file results--", "alpha.cs"], controller.RowTexts);
		Assert.AreEqual("my_alpha_helper.cs", controller.Controller.State.ActiveItem!.Label);
	}

	[TestMethod]
	public void Open_AnOpenDocumentComesFirstUnderAnyQueryToo()
	{
		using var host = new FileListTestHost();
		string open = host.Write("deep/my_alpha_helper.cs");

		host.Write("alpha.cs");

		using FileQuickPickProvider provider = host.CreateProvider(listOpenTabs: () =>
			[new OpenTabDescriptor("my_alpha_helper.cs", DocumentUri.FromLocalPath(open), true)]
		);

		using var controller = new QuickPickTestHost(provider);

		controller.Open();
		controller.Type("alpha");

		Assert.AreSequenceEqual(["--recently opened--", "my_alpha_helper.cs", "--file results--", "alpha.cs"], controller.RowTexts);
	}

	[TestMethod]
	public void Open_APathQuery_MatchesTheFolderAndPrefersTheFileNameWithoutASeparator()
	{
		using var host = new FileListTestHost();

		host.Write("lib/util.lua");
		host.Write("util/readme.md");
		host.Write("src/main.lua");

		using FileQuickPickProvider provider = host.CreateProvider();
		using var controller = new QuickPickTestHost(provider);

		controller.Open();
		controller.Type("lib/ut");

		Assert.AreSequenceEqual(["--file results--", "util.lua"], controller.RowTexts);
		Assert.IsNotEmpty(controller.Controller.State.ActiveItem!.LabelHighlights);

		controller.Type("util");

		Assert.AreSequenceEqual(["--file results--", "util.lua", "readme.md"], controller.RowTexts);
	}

	[TestMethod]
	public void Open_AQueryWithoutAMatch_SaysSo()
	{
		using var host = new FileListTestHost();

		host.Write("a.txt");

		using FileQuickPickProvider provider = host.CreateProvider();
		using var controller = new QuickPickTestHost(provider);

		controller.Open();
		controller.Type("zzzz");

		Assert.AreSequenceEqual(["!No matching files"], controller.RowTexts);
	}

	[TestMethod]
	public void Refresh_AfterAFileWasCreatedAndDeleted_ShowsTheNewListAndKeepsTheActiveFile()
	{
		using var host = new FileListTestHost();
		string doomed = host.Write("a_doomed.txt");

		host.Write("b_kept.txt");

		using FileQuickPickProvider provider = host.CreateProvider();
		using var controller = new QuickPickTestHost(provider);

		controller.Open();
		controller.Controller.MoveActiveRow(1);

		Assert.AreEqual("b_kept.txt", controller.Controller.State.ActiveItem!.Label);

		File.Delete(doomed);

		string created = host.Write("c_created.txt");

		host.DeliverAsync(new FileChange(doomed, FileChangeKind.Deleted), new FileChange(created, FileChangeKind.Created)).GetAwaiter().GetResult();
		controller.Refresh();

		Assert.AreSequenceEqual(["--file results--", "b_kept.txt", "c_created.txt"], controller.RowTexts);
		Assert.AreEqual("b_kept.txt", controller.Controller.State.ActiveItem!.Label);
	}

	[TestMethod]
	public void AcceptAsync_ThroughTheController_OpensTheFileAndListsItFirstTheNextTime()
	{
		using var host = new FileListTestHost();

		List<string> opened = [];
		string wanted = host.Write("zzz/wanted.txt");

		host.Write("a.txt");

		using FileQuickPickProvider provider = host.CreateProvider(
			openFileAsync: (request, _) =>
			{
				opened.Add(request.FilePath);
				return Task.CompletedTask;
			}
		);

		using var controller = new QuickPickTestHost(provider);

		controller.Open();
		controller.Type("wanted");

		Assert.IsTrue(controller.Accept());
		Assert.AreSequenceEqual([wanted], opened);

		controller.Open();

		Assert.AreSequenceEqual(["--recently opened--", "wanted.txt", "--file results--", "a.txt"], controller.RowTexts);
	}

	[TestMethod]
	public void AcceptAsync_AFileNameWithALineAndAColumn_RanksByTheNameAndOpensAtThePosition()
	{
		using var host = new FileListTestHost();

		List<FileOpenRequest> opened = [];
		string wanted = host.Write("zzz/wanted.txt");

		host.Write("a.txt");

		using FileQuickPickProvider provider = host.CreateProvider(
			openFileAsync: (request, _) =>
			{
				opened.Add(request);
				return Task.CompletedTask;
			}
		);

		using var controller = new QuickPickTestHost(provider);

		controller.Open();
		controller.Type("wanted:12:5");

		Assert.AreSequenceEqual(["--file results--", "wanted.txt"], controller.RowTexts);
		Assert.IsTrue(controller.Accept());
		Assert.AreSequenceEqual([new FileOpenRequest(wanted, new LineColumnQuery(12, 5))], opened);
	}

	[TestMethod]
	public void Open_AFileNameAndAColonWithoutADigit_StillRanksByTheName()
	{
		using var host = new FileListTestHost();

		host.Write("wanted.txt");
		host.Write("a.txt");

		using FileQuickPickProvider provider = host.CreateProvider();
		using var controller = new QuickPickTestHost(provider);

		controller.Open();
		controller.Type("wanted:");

		Assert.AreSequenceEqual(["--file results--", "wanted.txt"], controller.RowTexts);
	}

	[TestMethod]
	public void Open_TheFirstWalk_DoesNotBlockTheDispatcherAndRunsOnAnotherThread()
	{
		using var host = new FileListTestHost();
		using var started = new ManualResetEventSlim();
		using var release = new ManualResetEventSlim();

		int walkThread = -1;

		host.Write("a.txt");

		host.Enumerator = (folderPath, root, filter, _, _, token) =>
		{
			walkThread = Environment.CurrentManagedThreadId;
			started.Set();
			release.Wait(s_wait, token);

			return FileTreeWalker.EnumerateFiles(folderPath, root, filter, cancellationToken: token);
		};

		using FileQuickPickProvider provider = host.CreateProvider();
		using var controller = new QuickPickTestHost(provider);

		controller.Controller.Open();

		Assert.IsTrue(started.Wait(s_wait));
		Assert.AreNotEqual(controller.Dispatcher.OwnerThreadId, walkThread);

		// The dispatcher is free while the walk is held: it keeps running its work and the state shows no rows yet.
		controller.Dispatcher.PumpUntilIdle();

		Assert.IsTrue(controller.Controller.State.IsOpen);
		Assert.IsEmpty(controller.Controller.State.Rows);

		release.Set();
		controller.Dispatcher.PumpUntil(() => controller.Controller.State.Rows.Count > 0);

		Assert.AreSequenceEqual(["--file results--", "a.txt"], controller.RowTexts);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public async Task TheFileWatcher_FollowsACreatedAndADeletedFileInTheFolder()
	{
		using var folder = new TemporaryFolder("quickpick-live-");

		File.WriteAllText(Path.Combine(folder.Path, "first.txt"), "text");

		using var provider = new FileQuickPickProvider([folder.Path], LocalPathComparisonPolicy.ForCurrentPlatform, (_, _) => Task.CompletedTask);
		using var changed = new ManualResetEventSlim();

		provider.FilesChanged += (_, _) => changed.Set();

		Assert.AreSequenceEqual(["first.txt"], (await ItemsAsync(provider)).Select(item => item.Label));

		string created = Path.Combine(folder.Path, "second.txt");

		File.WriteAllText(created, "text");

		await TestPolling.UntilAsync(() => ItemsAsync(provider).GetAwaiter().GetResult().Any(item => item.Label == "second.txt"), s_wait);
		await TestPolling.UntilAsync(() => changed.IsSet, s_wait);

		File.Delete(created);

		await TestPolling.UntilAsync(() => ItemsAsync(provider).GetAwaiter().GetResult().All(item => item.Label != "second.txt"), s_wait);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	[DataRow(true, 1)]
	[DataRow(false, 2)]
	public async Task TheGlobCasing_FollowsThePathComparison(bool ignoreCase, int expectedFileCount)
	{
		using var folder = new TemporaryFolder("quickpick-casing-");

		Directory.CreateDirectory(Path.Combine(folder.Path, "bin"));

		File.WriteAllText(Path.Combine(folder.Path, "bin", "inner.txt"), "text");
		File.WriteAllText(Path.Combine(folder.Path, "keep.txt"), "text");

		using var provider = new FileQuickPickProvider(
			rootFolderPaths: [folder.Path],
			pathComparison: new LocalPathComparisonPolicy(ignoreCase),
			openFileAsync: (_, _) => Task.CompletedTask,
			options: new FileQuickPickOptions { ExcludeGlobs = ["BIN"] }
		);

		Assert.HasCount(expectedFileCount, await ItemsAsync(provider));
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	[DataRow(true, 1)]
	[DataRow(false, 2)]
	public async Task ARecentFileAndAnOpenDocumentSpelledInAnotherCase_AreOneRowWhereThePathComparisonIgnoresCase(
		bool ignoreCase,
		int expectedRowCount
	)
	{
		using var folder = new TemporaryFolder("quickpick-casing-");
		string path = Path.Combine(folder.Path, "a.txt");

		File.WriteAllText(path, "text");

		using var provider = new FileQuickPickProvider(
			rootFolderPaths: [folder.Path],
			pathComparison: new LocalPathComparisonPolicy(ignoreCase),
			openFileAsync: (_, _) => Task.CompletedTask,
			listOpenTabs: () => [new OpenTabDescriptor("A.TXT", DocumentUri.FromLocalPath(Path.Combine(folder.Path, "A.TXT")), isDirty: false)]
		);

		Assert.HasCount(expectedRowCount, await ItemsAsync(provider, "", path));
	}

	private sealed class StubRecentStore(params string[] keys) : IQuickPickRecentStore
	{
		public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LoadAsync(CancellationToken cancellationToken)
		{
			return Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(
				new Dictionary<string, IReadOnlyList<string>> { [string.Empty] = keys }
			);
		}

		public Task<bool> SaveAsync(IReadOnlyDictionary<string, IReadOnlyList<string>> keysByPrefix, CancellationToken cancellationToken) => Task.FromResult(true);
	}
}
