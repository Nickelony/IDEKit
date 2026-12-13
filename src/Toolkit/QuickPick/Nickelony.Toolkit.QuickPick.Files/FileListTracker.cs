using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.FileWatching;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.Toolkit.QuickPick.Files;

/// <summary>
/// Keeps the list of files below the root folders, walking each root once and then applying what its file
/// watcher reports.
/// </summary>
/// <remarks>
/// <para>
/// The first query starts a watcher per root and one walk of every root on a pool thread. A change that a watcher
/// reports during the walk is checked again after the walk is installed. After that, the tracker never walks
/// to answer a query, because each created, deleted or moved file or folder is applied
/// as it is reported. <see cref="RootFolderWatchSupervisor"/> owns the watchers, and it asks this tracker to walk
/// again after a replacement and to drop the files of a root that is gone.
/// </para>
/// <para>
/// A change is applied by asking the file system what is at the path now, never by trusting the kind of the report,
/// so late or out-of-order reports cannot leave a stale file behind.
/// </para>
/// <para>
/// Three locks nest in this order, the outermost first:
/// </para>
/// <list type="number">
/// <item><description>The walk lock admits one walk, or the drop of a root, at a time.</description></item>
/// <item>
/// <description>The reconcile lock serializes the application of changes with the installation of a walk.</description>
/// </item>
/// <item>
/// <description>The state lock guards the list and is never held while the file system is read.</description>
/// </item>
/// </list>
/// </remarks>
internal sealed class FileListTracker : IDisposable
{
	private readonly string[] _rootFolderPaths;
	private readonly PathGlobFilter _filter;
	private readonly int _maxFiles;
	private readonly FileEnumerator _enumerate;
	private readonly IFileTreeFileSystem _fileSystem;
	private readonly bool _honorsGitIgnore;
	private readonly FileTreeEntryFilter? _entryFilter;
	private readonly QuickPickGroup _fileGroup;
	private readonly Action<Exception> _reportFault;
	private readonly CancellationTokenSource _lifetime = new();
	private readonly CancellationToken _lifetimeToken;

	private readonly object _walkLock = new();
	private readonly object _reconcileLock = new();
	private readonly object _stateLock = new();

	private readonly RootFolderWatchSupervisor _watchers;

	private Dictionary<string, QuickPickItem> _items;
	private HashSet<string> _folders;
	private HashSet<string>? _pending;
	private FileListSnapshot? _snapshot;
	private Task? _ready;

	private bool _isDisposed;
	private bool _isRescanRequested;
	private bool _isRescanQueued;

	private int _walkCount;

	/// <param name="rootFolderPaths">The root folders, as absolute paths.</param>
	/// <param name="filter">Decides which files and folders stay out of the list.</param>
	/// <param name="maxFiles">The largest number of files the list holds.</param>
	/// <param name="createWatcher">Creates the watcher of a root.</param>
	/// <param name="enumerate">Enumerates the files below a folder.</param>
	/// <param name="fileSystem">Answers what is at a path, which decides what a report of the watcher changes.</param>
	/// <param name="honorsGitIgnore">
	/// Whether the <c>.gitignore</c> files of the roots keep files out of the list.
	/// </param>
	/// <param name="entryFilter">
	/// Judges each entry after the globs and the <c>.gitignore</c> files, or <see langword="null"/> to judge none.
	/// </param>
	/// <param name="pathComparison">The comparison that decides which paths are one file.</param>
	/// <param name="fileGroup">The group of the items of the files.</param>
	/// <param name="timeProvider">The clock that measures the retry interval of a watcher.</param>
	/// <param name="reportFault">Receives each failure the tracker contained.</param>
	/// <exception cref="ArgumentException">
	/// A root is <see langword="null"/>, empty, relative or listed twice.
	/// </exception>
	internal FileListTracker(
		IReadOnlyList<string> rootFolderPaths,
		PathGlobFilter filter,
		int maxFiles,
		FileWatcherFactory createWatcher,
		FileEnumerator enumerate,
		IFileTreeFileSystem fileSystem,
		bool honorsGitIgnore,
		FileTreeEntryFilter? entryFilter,
		LocalPathComparisonPolicy pathComparison,
		QuickPickGroup fileGroup,
		TimeProvider timeProvider,
		Action<Exception> reportFault
	)
	{
		PathComparison = pathComparison;

		_rootFolderPaths = [.. LocalPath.NormalizeRoots(rootFolderPaths, new DocumentIdentityPolicy { DefaultPathComparison = pathComparison })];
		_filter = filter;
		_maxFiles = maxFiles;
		_enumerate = enumerate;
		_fileSystem = fileSystem;
		_honorsGitIgnore = honorsGitIgnore;
		_entryFilter = entryFilter;
		_fileGroup = fileGroup;
		_reportFault = reportFault;
		_lifetimeToken = _lifetime.Token;

		_watchers = new RootFolderWatchSupervisor(
			rootFolderPaths: _rootFolderPaths,
			createWatcher,
			timeProvider,
			handleBatchAsync: HandleBatchAsync,
			rescan: () => Walk(isRescan: true, startsQueuedRescan: false),
			rootMissing: DropRoot,
			directoryExists: fileSystem.DirectoryExists,
			reportFault
		);

		_items = new Dictionary<string, QuickPickItem>(pathComparison.Comparer);
		_folders = new HashSet<string>(pathComparison.Comparer);

		if (entryFilter is not null)
			entryFilter.Changed += HandleEntryFilterChanged;
	}

	/// <summary>Raised on a pool thread after the list changed.</summary>
	internal event EventHandler? Changed;

	/// <summary>
	/// The comparison that decides which paths are one file, which the provider keys its own tables by.
	/// </summary>
	internal LocalPathComparisonPolicy PathComparison { get; }

	/// <summary>
	/// The number of walks that were installed, which a test reads to tell a change applied by the watcher from a walk.
	/// </summary>
	internal int WalkCount => Volatile.Read(ref _walkCount);

	/// <summary>Starts the watchers and the first walk when no query did, and waits for the first walk.</summary>
	/// <param name="cancellationToken">A token that stops the wait, not the walk.</param>
	/// <returns>A task that completes when the list holds the first walk.</returns>
	/// <exception cref="ObjectDisposedException">The tracker was disposed before the call.</exception>
	/// <exception cref="OperationCanceledException">The tracker was disposed during the wait.</exception>
	internal async Task EnsureStartedAsync(CancellationToken cancellationToken)
	{
		Task ready;

		lock (_stateLock)
		{
			ObjectDisposedException.ThrowIf(_isDisposed, this);

			// The query token stops the wait of one query, not the shared walk, which only a disposal stops.
			_ready ??= Task.Run(StartAndWalk, CancellationToken.None);
			ready = _ready;
		}

		if (ready.IsCompleted)
			_watchers.RetryUnwatched();

		await ready.WaitAsync(cancellationToken).ConfigureAwait(false);

		ThrowIfStopped();
	}

	/// <summary>Ends a wait that outlived the tracker.</summary>
	/// <exception cref="OperationCanceledException">The tracker was disposed.</exception>
	internal void ThrowIfStopped() => _lifetimeToken.ThrowIfCancellationRequested();

	/// <summary>Returns the list as it is now.</summary>
	/// <returns>The files in list order; an empty list after disposal.</returns>
	internal FileListSnapshot Capture()
	{
		lock (_stateLock)
		{
			if (_snapshot is not null)
				return _snapshot;

			QuickPickItem[] items = [.. _items.Values];

			Array.Sort(items, CompareItems);

			Dictionary<string, int> indexByPath = new(items.Length, PathComparison.Comparer);

			for (int index = 0; index < items.Length; index++)
				indexByPath[items[index].Key] = index;

			return _snapshot = new FileListSnapshot(items, indexByPath);
		}
	}

	/// <summary>Stops the watchers and the walk, and empties the list.</summary>
	public void Dispose()
	{
		lock (_stateLock)
		{
			if (_isDisposed)
				return;

			_isDisposed = true;
			_items = new Dictionary<string, QuickPickItem>(PathComparison.Comparer);
			_folders = new HashSet<string>(PathComparison.Comparer);
			_pending = null;
			_snapshot = null;
		}

		if (_entryFilter is not null)
			_entryFilter.Changed -= HandleEntryFilterChanged;

		_lifetime.Cancel();

		_watchers.Dispose();
		_lifetime.Dispose();
	}

	private static int CompareItems(QuickPickItem left, QuickPickItem right)
	{
		int byFolder = string.Compare(left.Description, right.Description, StringComparison.OrdinalIgnoreCase);

		if (byFolder != 0)
			return byFolder;

		int byName = string.Compare(left.Label, right.Label, StringComparison.OrdinalIgnoreCase);

		return byName != 0 ? byName : string.CompareOrdinal(left.Key, right.Key);
	}

	private bool IsBelow(string rootFolderPath, string path) => path.Length > rootFolderPath.Length && LocalPath.IsFolderOrDescendant(path, rootFolderPath, PathComparison);

	private void StartAndWalk()
	{
		// The watchers start first, so a change made while the walk runs reaches the tracker as a held-back report.
		_watchers.StartAll();

		try
		{
			Walk(isRescan: false, startsQueuedRescan: false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// The first walk is awaited by the queries, so a fault is reported and the list stays empty instead of failing every query.
			_reportFault(exception);
		}
	}

	private void Walk(bool isRescan, bool startsQueuedRescan)
	{
		lock (_walkLock)
		{
			// Taking the reconcile lock first lets a change that is being applied finish, and the walk reads the file system after it.
			lock (_reconcileLock)
			{
				lock (_stateLock)
				{
					if (_isDisposed)
						return;

					_pending = [];

					// A .gitignore change from now on is held back and requests a rescan after this walk, so the queued rescan has started.
					if (startsQueuedRescan)
						_isRescanQueued = false;
				}
			}

			Dictionary<string, QuickPickItem> items = new(PathComparison.Comparer);
			HashSet<string> folders = new(PathComparison.Comparer);

			try
			{
				// The roots take the bound in order, so an earlier root can leave none of it for a later one.
				for (int index = 0; index < _rootFolderPaths.Length && items.Count < _maxFiles; index++)
					WalkRoot(index, items, folders);
			}
			catch (OperationCanceledException)
			{
				// The tracker was disposed while it walked, and a disposed tracker keeps no list.
				return;
			}

			bool changed;
			bool rescans;

			lock (_reconcileLock)
			{
				HashSet<string> held;

				lock (_stateLock)
				{
					if (_isDisposed)
						return;

					held = _pending ?? [];

					_items = items;
					_folders = folders;
					_snapshot = null;
					_pending = null;
					_walkCount++;

					rescans = _isRescanRequested;
					_isRescanRequested = false;
				}

				changed = Reconcile(held);
			}

			if (isRescan || changed)
				RaiseChanged();

			// A .gitignore changed while this walk ran, so the walk may have read the old patterns.
			if (rescans)
				StartRescan();
		}
	}

	// A rescan that is queued and has not started yet reads every .gitignore as it stands when it starts, so it serves the changes that arrive
	// before then, and one walk replaces a walk for each report.
	private void StartRescan()
	{
		lock (_stateLock)
		{
			if (_isDisposed || _isRescanQueued)
				return;

			_isRescanQueued = true;
		}

		_ = Task.Run(RescanAfterGitIgnoreChange);
	}

	// A change of the filter can show or hide files anywhere, so the roots are walked again; a walk that is running may have read the old answers, so it asks for one more.
	private void HandleEntryFilterChanged(object? sender, EventArgs e)
	{
		lock (_stateLock)
		{
			// A tracker that listed nothing yet reads the filter in its first walk.
			if (_isDisposed || _ready is null)
				return;

			if (_pending is not null)
			{
				_isRescanRequested = true;
				return;
			}
		}

		StartRescan();
	}

	private void RescanAfterGitIgnoreChange()
	{
		try
		{
			Walk(isRescan: true, startsQueuedRescan: true);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			_reportFault(exception);
		}
	}

	// One filter per root serves a whole batch of changes, so the .gitignore files are read once for it.
	private GitIgnoreFilter? GitIgnoreOf(GitIgnoreFilter?[] gitIgnores, int index) =>
		_honorsGitIgnore ? gitIgnores[index] ??= CreateGitIgnore(_rootFolderPaths[index]) : null;

	private GitIgnoreFilter? CreateGitIgnore(string rootFolderPath) => _honorsGitIgnore ? new GitIgnoreFilter(rootFolderPath, _fileSystem, PathComparison) : null;

	private void WalkRoot(int index, Dictionary<string, QuickPickItem> items, HashSet<string> folders)
	{
		string rootFolderPath = _rootFolderPaths[index];

		string? lastFolder = null;
		string? lastDescription = null;

		try
		{
			foreach (string path in _enumerate(rootFolderPath, rootFolderPath, _filter, CreateGitIgnore(rootFolderPath), _entryFilter, _lifetimeToken))
			{
				if (items.Count >= _maxFiles)
					return;

				string folder = Path.GetDirectoryName(path) ?? rootFolderPath;

				// The files of one folder come out together, so they share one description.
				if (!string.Equals(folder, lastFolder, StringComparison.Ordinal))
				{
					lastFolder = folder;
					lastDescription = LocalPath.DescribeFolder(_rootFolderPaths, folder, PathComparison);
				}

				if (items.TryAdd(path, CreateItem(path, lastDescription)))
					AddFolders(folders, rootFolderPath, folder);
			}
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			_reportFault(exception);
		}
	}

	// A root that is gone lists no file: its owner saw its watcher fail or fail to start, and the root does not exist.
	private void DropRoot(int index)
	{
		bool dropped;

		lock (_walkLock)
		{
			lock (_reconcileLock)
			{
				lock (_stateLock)
				{
					if (_isDisposed)
						return;

					string rootFolderPath = _rootFolderPaths[index];
					string[] keys = [.. _items.Keys.Where(key => LocalPath.IsFolderOrDescendant(key, rootFolderPath, PathComparison))];

					foreach (string key in keys)
						_items.Remove(key);

					_folders.RemoveWhere(folder => LocalPath.IsFolderOrDescendant(folder, rootFolderPath, PathComparison));

					dropped = keys.Length > 0;

					if (dropped)
						_snapshot = null;
				}
			}
		}

		if (dropped)
			RaiseChanged();
	}

	private Task HandleBatchAsync(FileChangeBatch batch)
	{
		bool changed;

		// Any change of a .gitignore, its content included, can include or exclude files anywhere below its folder, so the list is built again.
		bool changesPatterns = _honorsGitIgnore && batch.Changes.Any(static change => IsGitIgnoreFile(change.FilePath));

		lock (_reconcileLock)
		{
			lock (_stateLock)
			{
				if (_isDisposed)
					return Task.CompletedTask;

				// While a walk runs, its result would replace what the batch changes, so the batch waits for the walk.
				if (_pending is not null)
				{
					foreach (string path in ChangedPaths(batch))
						_pending.Add(path);

					_isRescanRequested |= changesPatterns;

					return Task.CompletedTask;
				}
			}

			changed = Reconcile(ChangedPaths(batch));
		}

		if (changed)
			RaiseChanged();

		if (changesPatterns)
			StartRescan();

		return Task.CompletedTask;
	}

	// A change of content leaves the list as it is. A rename changes two paths, though the stock watcher reports one only when the host
	// supplies a watcher (FileQuickPickOptions.CreateWatcher) that asks for renames.
	private static IEnumerable<string> ChangedPaths(FileChangeBatch batch)
	{
		foreach (FileChange change in batch.Changes)
		{
			if (change.Kind == FileChangeKind.Changed)
				continue;

			if (change.Kind == FileChangeKind.Renamed && change.OldFilePath is not null)
				yield return change.OldFilePath;

			yield return change.FilePath;
		}
	}

	private static bool IsGitIgnoreFile(string path) =>
		string.Equals(Path.GetFileName(path), GitIgnoreFilter.FileName, StringComparison.OrdinalIgnoreCase);

	private bool Reconcile(IEnumerable<string> paths)
	{
		bool changed = false;
		var gitIgnores = new GitIgnoreFilter?[_rootFolderPaths.Length];

		// A batch judges each folder above its paths once.
		Dictionary<string, bool> shownFolders = new(PathComparison.Comparer);

		foreach (string path in paths)
		{
			try
			{
				changed |= ReconcilePath(path, gitIgnores, shownFolders);
			}
			catch (Exception exception) when (exception is not OperationCanceledException)
			{
				// One path that cannot be applied must not keep the others of its batch out of the list.
				_reportFault(exception);
			}
		}

		return changed;
	}

	// Brings the list in line with what the file system holds at one path now.
	private bool ReconcilePath(string path, GitIgnoreFilter?[] gitIgnores, Dictionary<string, bool> shownFolders)
	{
		int index = IndexOfRoot(path);

		if (
			index < 0
			|| !LocalPath.TryGetRelativePathWithSlashes(
				normalizedPath: path,
				normalizedFolder: _rootFolderPaths[index],
				pathComparison: PathComparison,
				out string relativePath
			)
			|| _filter.MatchesPathOrAncestor(relativePath)
		)
		{
			return false;
		}

		FileAttributes attributes;

		try
		{
			attributes = _fileSystem.GetAttributes(path);
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return Remove(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			// A path that cannot be read now is neither listed nor dropped, and the report of its next change decides.
			return false;
		}

		// A link is not listed, because the walk does not enter one.
		if ((attributes & FileAttributes.ReparsePoint) != 0)
			return Remove(path);

		bool isDirectory = (attributes & FileAttributes.Directory) != 0;

		// A path that the patterns now exclude leaves the list, as the walk would have left it out.
		if (GitIgnoreOf(gitIgnores, index)?.Excludes(path, isDirectory) == true)
			return Remove(path);

		// A path that the filter of the host judges anything but shown leaves the list, as the walk would have left it out.
		if (!IsShown(path, index, relativePath, attributes, shownFolders))
			return Remove(path);

		string actual = ToSpellingOnDisk(path);

		return isDirectory ? AddTree(index, actual) : Add(index, actual);
	}

	// An entry is shown when the filter shows it and every folder above it up to the root, which the batch judges once each.
	private bool IsShown(string path, int index, string relativePath, FileAttributes attributes, Dictionary<string, bool> shownFolders)
	{
		if (_entryFilter is not { } filter)
			return true;

		string rootFolderPath = _rootFolderPaths[index];
		Stack<string> folders = new();

		for (string? folder = Path.GetDirectoryName(path); folder is { } && IsBelow(rootFolderPath, folder); folder = Path.GetDirectoryName(folder))
			folders.Push(folder);

		while (folders.TryPop(out string? above))
		{
			if (!IsFolderShown(filter, folder: above, rootFolderPath, shownFolders))
				return false;
		}

		var entry = new FileTreeEntry(path, Path.GetFileName(path), (attributes & FileAttributes.Directory) != 0) { Attributes = attributes };

		return filter.GetVisibility(entry, relativePath) == FileTreeEntryVisibility.Shown;
	}

	private bool IsFolderShown(FileTreeEntryFilter filter, string folder, string rootFolderPath, Dictionary<string, bool> shownFolders)
	{
		if (shownFolders.TryGetValue(folder, out bool isShown))
			return isShown;

		FileAttributes attributes;

		try
		{
			attributes = _fileSystem.GetAttributes(folder);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			// A folder that cannot be read now decides nothing, and the path below it is judged by the entries it can read.
			return true;
		}

		if (
			!LocalPath.TryGetRelativePathWithSlashes(
				normalizedPath: folder,
				normalizedFolder: rootFolderPath,
				pathComparison: PathComparison,
				out string relativePath
			)
		)
		{
			return true;
		}

		var entry = new FileTreeEntry(folder, Path.GetFileName(folder), IsDirectory: true) { Attributes = attributes };

		return shownFolders[folder] = filter.GetVisibility(entry, relativePath) == FileTreeEntryVisibility.Shown;
	}

	// A report spells the path as the change named it, which after a casing-only rename is the old spelling, so the name on disk wins.
	// The uncached resolver lists on every call, so it sees the rename and is safe to share between threads; where a folder holds several
	// spellings of the name, it takes the one the report named.
	private string ToSpellingOnDisk(string path)
	{
		if (!PathComparison.IgnoreCase)
			return path;

		string name = Path.GetFileName(path);
		string? parent = Path.GetDirectoryName(path);

		if (parent is null || name.Length == 0)
			return path;

		return _fileSystem.GetPathOnDisk(parent, name);
	}

	private bool AddTree(int index, string folder)
	{
		bool added = false;

		try
		{
			foreach (string path in _enumerate(folder, _rootFolderPaths[index], _filter, CreateGitIgnore(_rootFolderPaths[index]), _entryFilter, _lifetimeToken))
				added |= Add(index, path);
		}
		catch (OperationCanceledException)
		{
			// A disposal stops the listing, and what it listed so far is dropped with the list.
		}
		catch (Exception exception)
		{
			_reportFault(exception);
		}

		return added;
	}

	private bool Add(int index, string path)
	{
		lock (_stateLock)
		{
			if (_isDisposed)
				return false;

			if (_items.TryGetValue(path, out QuickPickItem? existing))
			{
				// The file is listed, so only another spelling of its name, from a rename that changed the casing alone, changes the entry.
				if (string.Equals(existing.Key, path, StringComparison.Ordinal))
					return false;

				_items.Remove(path);
			}
			else if (_items.Count >= _maxFiles)
			{
				return false;
			}

			string folder = Path.GetDirectoryName(path) ?? _rootFolderPaths[index];

			_items.Add(path, CreateItem(path, LocalPath.DescribeFolder(_rootFolderPaths, folder, PathComparison)));
			AddFolders(_folders, _rootFolderPaths[index], folder);
			_snapshot = null;

			return true;
		}
	}

	private bool Remove(string path)
	{
		lock (_stateLock)
		{
			bool removed = _items.Remove(path);

			// A folder is no key of the list, so the folders that hold files tell a deleted or moved folder from a deleted file.
			if (_folders.Remove(path))
			{
				foreach (string key in _items.Keys.Where(key => LocalPath.IsFolderOrDescendant(key, path, PathComparison)).ToArray())
					_items.Remove(key);

				_folders.RemoveWhere(folder => LocalPath.IsFolderOrDescendant(folder, path, PathComparison));
				removed = true;
			}

			if (removed)
				_snapshot = null;

			return removed;
		}
	}

	private int IndexOfRoot(string path)
	{
		for (int index = 0; index < _rootFolderPaths.Length; index++)
		{
			if (IsBelow(_rootFolderPaths[index], path))
				return index;
		}

		return -1;
	}

	// Records the folder and the ones above it, up to the root, so a deleted folder is known as one.
	private static void AddFolders(HashSet<string> folders, string rootFolderPath, string folder)
	{
		string? current = folder;

		while (current is { } && current.Length > rootFolderPath.Length && folders.Add(current))
			current = Path.GetDirectoryName(current);
	}

	private QuickPickItem CreateItem(string path, string? description) =>
		new(path, Path.GetFileName(path)) { Description = description, Group = _fileGroup };

	private void RaiseChanged() => CallbackContainment.TryRun(() => Changed?.Invoke(this, EventArgs.Empty), _reportFault);
}
