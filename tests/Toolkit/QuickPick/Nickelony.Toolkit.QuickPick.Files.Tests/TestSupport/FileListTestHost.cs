using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.FileWatching;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.Toolkit.QuickPick.Files.Tests;

/// <summary>
/// A folder of files on disk with the pieces of the quick-open file list wired over it: a recording factory in place
/// of the real file watchers, an enumerator a test can wrap, a clock a test moves, and the faults the list reported.
/// </summary>
/// <remarks>
/// A test writes and deletes files on disk and then delivers the report a watcher would have made, so the list changes
/// without a timer and without the real watcher.
/// </remarks>
internal sealed class FileListTestHost : IDisposable
{
	private readonly List<FileListTracker> _trackers = [];

	public FileListTestHost()
	{
		Root = Folder.Path;

		Enumerator = (folderPath, root, filter, gitIgnore, entryFilter, cancellationToken) =>
			FileTreeWalker.EnumerateFiles(folderPath, root, filter, FileSystem, gitIgnore, entryFilter, cancellationToken);
	}

	public static LocalPathComparisonPolicy PathComparison { get; } = LocalPathComparisonPolicy.ForCurrentPlatform;

	public static QuickPickGroup FileGroup { get; } = new("files", "file results") { Order = 1 };

	/// <summary>The folder that holds the files, which is the only root unless a test passes others.</summary>
	public string Root { get; }

	public TemporaryFolder Folder { get; } = new("quickpick-files-");

	/// <summary>The watchers the list created, which a test delivers reports through.</summary>
	public RecordingFileWatcherFactory Watchers { get; } = new();

	/// <summary>The clock that measures the retry interval of a watcher, which a test moves.</summary>
	public FakeTimeProvider Clock { get; } = new();

	/// <summary>The faults the list reported.</summary>
	public List<Exception> Faults { get; } = [];

	/// <summary>
	/// Enumerates the files below a folder; defaults to the real walk, and a test wraps it to count or hold the walk.
	/// </summary>
	public FileEnumerator Enumerator { get; set; }

	/// <summary>Reads the folders and the attributes behind the list; defaults to the local disk.</summary>
	public IFileTreeFileSystem FileSystem { get; set; } = LocalFileTreeFileSystem.Instance;

	/// <summary>Whether the trackers of the host read the .gitignore files.</summary>
	public bool HonorsGitIgnore { get; set; }

	/// <summary>
	/// The filter of the host that the trackers of the host judge each entry by, or <see langword="null"/> for none.
	/// </summary>
	public FileTreeEntryFilter? EntryFilter { get; set; }

	/// <summary>Gets the full path of a path below the folder, written with slashes.</summary>
	public string PathOf(string relativePath) => System.IO.Path.GetFullPath(System.IO.Path.Combine(Root, relativePath));

	/// <summary>Writes a file below the folder, creating the folders above it.</summary>
	public string Write(string relativePath, string content = "text")
	{
		string path = PathOf(relativePath);

		System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
		File.WriteAllText(path, content);

		return path;
	}

	/// <summary>
	/// Creates a tracker over the folder, or over the given root folders, that disposal of the host disposes.
	/// </summary>
	public FileListTracker CreateTracker(
		IReadOnlyList<string>? rootFolderPaths = null,
		IReadOnlyList<string>? excludeGlobs = null,
		int maxFiles = 50_000,
		QuickPickGroup? fileGroup = null
	)
	{
		var tracker = new FileListTracker(
			rootFolderPaths: rootFolderPaths ?? [Root],
			filter: new PathGlobFilter(excludeGlobs ?? [], PathComparison),
			maxFiles,
			createWatcher: Watchers.Factory,

			enumerate: (folderPath, root, filter, gitIgnore, entryFilter, cancellationToken) =>
				Enumerator(folderPath, root, filter, gitIgnore, entryFilter, cancellationToken),

			FileSystem,
			HonorsGitIgnore,
			EntryFilter,
			pathComparison: PathComparison,
			fileGroup: fileGroup ?? FileGroup,
			timeProvider: Clock,
			reportFault: Faults.Add
		);

		_trackers.Add(tracker);

		return tracker;
	}

	/// <summary>Creates a provider over a new tracker, with the given hooks.</summary>
	/// <param name="openFileAsync">Opens a file; defaults to doing nothing.</param>
	/// <param name="listOpenTabs">Lists the open documents, or <see langword="null"/> for none.</param>
	/// <param name="excludeGlobs">The globs of the options, unless <paramref name="options"/> is given.</param>
	/// <param name="maxFiles">The bound of the options, unless <paramref name="options"/> is given.</param>
	/// <param name="options">The options, whose globs and bound the tracker takes.</param>
	public FileQuickPickProvider CreateProvider(
		Func<FileOpenRequest, CancellationToken, Task>? openFileAsync = null,
		Func<IReadOnlyList<OpenTabDescriptor>>? listOpenTabs = null,
		IReadOnlyList<string>? excludeGlobs = null,
		int maxFiles = 50_000,
		FileQuickPickOptions? options = null
	)
	{
		options ??= new FileQuickPickOptions { ExcludeGlobs = excludeGlobs ?? [], MaxFiles = maxFiles };

		HonorsGitIgnore = options.HonorGitIgnore;
		EntryFilter = options.EntryFilter;

		return new(
			tracker: CreateTracker(
				excludeGlobs: options.ExcludeGlobs,
				maxFiles: options.MaxFiles,
				fileGroup: new QuickPickGroup("files", options.FileGroupLabel) { Order = 1 }
			),

			openFileAsync: openFileAsync ?? ((_, _) => Task.CompletedTask),
			listOpenTabs,
			options,
			reportFault: Faults.Add
		);
	}

	/// <summary>Delivers the report of the watcher of a root, as the watcher does after its debounce.</summary>
	/// <param name="root">The root whose newest watcher reports.</param>
	/// <param name="changes">The changes of the batch.</param>
	public Task DeliverAsync(string root, params FileChange[] changes)
	{
		RecordingFileWatcherFactory.Creation creation = Watchers.CreationsFor(root).Last(creation => creation.Watcher is not null);
		return creation.DispatchAsync(new FileChangeBatch(changes), CancellationToken.None);
	}

	public Task DeliverAsync(params FileChange[] changes) => DeliverAsync(Root, changes);

	/// <summary>Gets the full paths of the files in the list.</summary>
	public static string[] PathsOf(FileListTracker tracker) => [.. tracker.Capture().Items.Select(item => item.Key)];

	public void Dispose()
	{
		foreach (FileListTracker tracker in _trackers)
			tracker.Dispose();

		Folder.Dispose();
	}
}
