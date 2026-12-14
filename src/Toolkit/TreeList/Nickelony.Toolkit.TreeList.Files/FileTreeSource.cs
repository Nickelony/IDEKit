namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>
/// The files and folders below a root folder as the source of a tree list, listed on demand;
/// <see cref="StartWatching"/> follows the changes made outside the tree.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Folders come before files, and both are ordered by name. The key of an item is its path, compared by the rules
/// of <see cref="FileTreeSourceOptions.PathComparison"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A folder is read on a pool thread when it expands, so a large or slow folder shows a loading row.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="HandleFoldersChanged"/> reports the tree's own work, which the source remembers for a moment,
/// so the watcher's echo reloads nothing.
/// </description>
/// </item>
/// <item>
/// <description>
/// A reload keeps the expand state, selection and current row of the items that survive.
/// With compact folders on, a change also reloads the folder above the compact chain that holds it, since a new sibling
/// splits a compact row.
/// </description>
/// </item>
/// </list>
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md#files">tree list guide</see>
/// owns <see cref="StartWatching"/>, <see cref="FileTreeSourceOptions.Nesting"/>,
/// <see cref="FileTreeSourceOptions.EntryFilter"/> and the index of <see cref="FindMatchesAsync"/>.
/// </remarks>
public sealed class FileTreeSource
	: ITreeListSource<FileTreeItem, string>,
		ITreeListAncestorSource<string>,
		ITreeListFilterSource<string>,
		IDisposable
{
	private const int MaxWatcherRestartCount = 3;

	private static readonly TimeSpan s_watcherRestartDelay = TimeSpan.FromSeconds(1);
	private static readonly TimeSpan s_watcherRestartWindow = TimeSpan.FromMinutes(1);
	private static readonly Dictionary<string, string> s_noParents = [];

	private readonly IFileTreeFileSystem _fileSystem;
	private readonly FileTreeSourceOptions _options;
	private readonly FileChangeEchoLedger _echo;
	private readonly TimeProvider _timeProvider;
	private readonly FileWatcherFactory _createWatcher;
	private readonly CancellationTokenSource _lifetime = new();
	private readonly HashSet<string> _listedFolders;
	private readonly PathGlobFilter? _pathFilter;
	private readonly object _syncRoot = new();

	// The timestamps of the restarts that fall inside the window, oldest first, which the budget of restarts counts.
	private readonly Queue<long> _watcherRestarts = new();

	private IFileWatcher? _watcher;
	private IFileWatcher? _starting;

	private (IFileWatcher Watcher, Exception? Error)? _failureDuringStart;

	private IReadOnlyList<FileTreeItem>? _rootListing;
	private FileTreeIndex? _index;

	// The filter caches the rules it read, so a change of a .gitignore file replaces it.
	private GitIgnoreFilter? _gitIgnore;

	private bool _isDisposed;

	/// <summary>Creates a source that lists the root folder; call <see cref="StartWatching"/> to follow its changes.</summary>
	/// <param name="rootFolderPath">The root folder.</param>
	/// <param name="fileSystem">The file system to list.</param>
	/// <param name="options">The options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="timeProvider">The clock of the echo window, or <see langword="null"/> for the system clock.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rootFolderPath"/> or <paramref name="fileSystem"/> is <see langword="null"/>.
	/// </exception>
	public FileTreeSource(
		string rootFolderPath,
		IFileTreeFileSystem fileSystem,
		FileTreeSourceOptions? options = null,
		TimeProvider? timeProvider = null
	)
		: this(
			rootFolderPath: rootFolderPath ?? throw new ArgumentNullException(nameof(rootFolderPath)),
			fileSystem: fileSystem ?? throw new ArgumentNullException(nameof(fileSystem)),
			options,
			timeProvider,
			watcherFactory: null
		) { }

	// The factory lets a test script the watcher of the source; a null factory creates the watcher of the file system of the disk.
	internal FileTreeSource(
		string rootFolderPath,
		IFileTreeFileSystem fileSystem,
		FileTreeSourceOptions? options,
		TimeProvider? timeProvider,
		FileWatcherFactory? watcherFactory
	)
	{
		_fileSystem = fileSystem;
		_options = options ?? FileTreeSourceOptions.Default;
		_timeProvider = timeProvider ?? TimeProvider.System;
		_createWatcher = watcherFactory ?? CreateFileWatcher;

		RootFolderPath = LocalPath.Normalize(rootFolderPath);
		KeyComparer = _options.PathComparison.Comparer;

		_listedFolders = new HashSet<string>(KeyComparer);
		_pathFilter = _options.ExcludeGlobs.Count > 0 ? new PathGlobFilter(_options.ExcludeGlobs, _options.PathComparison) : null;
		_gitIgnore = CreateGitIgnore();

		_echo = new FileChangeEchoLedger(_timeProvider, _options.EchoWindow, KeyComparer);

		if (_options.EntryFilter is { } filter)
			filter.Changed += HandleEntryFilterChanged;

		string rootName = Path.GetFileName(RootFolderPath);
		RootItem = new FileTreeItem(RootFolderPath, rootName.Length > 0 ? rootName : RootFolderPath, IsDirectory: true);
	}

	/// <inheritdoc/>
	public event EventHandler<ItemsChangedEventArgs<string>>? ItemsChanged;

	/// <summary>
	/// Raised after the watcher failed while it was running, once the source reloaded everything and tried to start
	/// a new watcher.
	/// </summary>
	/// <remarks>
	/// Raised only after <see cref="StartWatching"/>, because a source whose watcher was never started has none to fail.
	/// The changes made while no watcher ran are not reported, so the reload is what brings them in. The source restarts a
	/// failed watcher within a budget of restarts, and a watcher that keeps failing is not replaced beyond it:
	/// <see cref="FileWatchFailedEventArgs.RestartOutcome"/> tells a restart that took from one that did not, or that was
	/// not tried. The event may be raised on any thread. A host that finds the tree without live updates afterwards calls
	/// <see cref="StartWatching"/> again.
	/// </remarks>
	public event EventHandler<FileWatchFailedEventArgs>? FileWatchFailed;

	/// <summary>The normalized path of the root folder.</summary>
	public string RootFolderPath { get; }

	/// <summary>
	/// The item of the root folder, which is the one top-level item when <see cref="FileTreeSourceOptions.ShowRoot"/>
	/// is set.
	/// </summary>
	public FileTreeItem RootItem { get; }

	/// <inheritdoc/>
	public IEqualityComparer<string> KeyComparer { get; }

	/// <inheritdoc/>
	public string GetKey(FileTreeItem item)
	{
		ArgumentNullException.ThrowIfNull(item);
		return item.FilePath;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The first call lists the root folder. Every later call answers from the listing that the last change
	/// of the root folder read, on the thread of that change, so the controller that reacts to the change on the UI
	/// thread reads no disk.
	/// </remarks>
	public IReadOnlyList<FileTreeItem> GetRoots()
	{
		if (_options.ShowRoot)
			return [RootItem];

		lock (_syncRoot)
		{
			if (_rootListing is { } cached)
				return cached;
		}

		IReadOnlyList<FileTreeItem> loaded = Map(ReadVisibleOrNothing(RootFolderPath, isDimmed: false));

		lock (_syncRoot)
		{
			_rootListing ??= loaded;
			return _rootListing;
		}
	}

	/// <inheritdoc/>
	public bool HasChildren(FileTreeItem item)
	{
		ArgumentNullException.ThrowIfNull(item);
		return item.IsDirectory || item.NestedItems.Count > 0;
	}

	/// <inheritdoc/>
	public bool TryGetChildren(FileTreeItem item, out IReadOnlyList<FileTreeItem> children)
	{
		ArgumentNullException.ThrowIfNull(item);

		// The files under a file came with the listing of its folder, and a folder is read when it expands.
		children = item.NestedItems;
		return !item.IsDirectory;
	}

	/// <inheritdoc/>
	public ValueTask<IReadOnlyList<FileTreeItem>> GetChildrenAsync(FileTreeItem item, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(item);

		if (!item.IsDirectory)
			return new ValueTask<IReadOnlyList<FileTreeItem>>(item.NestedItems);

		lock (_syncRoot)
			_ = _listedFolders.Add(item.FilePath);

		return new ValueTask<IReadOnlyList<FileTreeItem>>(
			Task.Run<IReadOnlyList<FileTreeItem>>(() => Map(ReadVisibleOrEmpty(item.FilePath, item.IsDimmed)), cancellationToken)
		);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// With <see cref="FileTreeSourceOptions.Nesting"/> set, the file that a nested file goes
	/// under is its last ancestor, which takes a read of its folder.
	/// </remarks>
	public IReadOnlyList<string> GetAncestorKeys(string key)
	{
		ArgumentNullException.ThrowIfNull(key);

		string path = LocalPath.Normalize(key);
		List<string> ancestors = GetFolderAncestorKeys(path);

		if (FindNestingParent(path) is { } parent)
			ancestors.Add(parent);

		return ancestors;
	}

	/// <summary>
	/// Finds the files and folders whose name matches a query anywhere below the root folder, from an index
	/// of the whole folder.
	/// </summary>
	/// <param name="query">The text and how a name matches it.</param>
	/// <param name="cancellationToken">A token that can cancel the search.</param>
	/// <returns>
	/// The matches with the folders above them, the best first,
	/// at most <see cref="FileTreeSourceOptions.MaxFilterMatches"/> of them.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="query"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The source was disposed.</exception>
	/// <remarks>
	/// In the substring mode the names that start with the text come first, and in the fuzzy
	/// mode the names that score highest do, with equal ranks in the order of the tree. An entry that the path filter
	/// or the ignore rules leave out is not found. The first call reads every folder below the root on a pool thread,
	/// which takes as long as a walk of the folder; later calls search the index in memory. The reloads of folders keep
	/// the index current, and <see cref="Refresh"/> of the whole tree drops it. A search that finds nothing returns
	/// an empty list.
	/// </remarks>
	public async ValueTask<IReadOnlyList<TreeListFilterMatch<string>>> FindMatchesAsync(
		TreeListFilterQuery query,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(query);

		FileTreeIndex index = GetOrCreateIndex();

		try
		{
			await index.Ready.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception) when (index.Ready.IsFaulted)
		{
			// A read that failed leaves nothing to search, so the next call reads again.
			DropIndex(index);
			throw;
		}

		return await Task.Run(() => FindMatches(index, query, cancellationToken), cancellationToken).ConfigureAwait(false);
	}

	private List<TreeListFilterMatch<string>> FindMatches(FileTreeIndex index, TreeListFilterQuery query, CancellationToken cancellationToken)
	{
		List<TreeListFilterMatch<string>> matches = [];

		foreach (FileTreeIndexMatch match in index.Find(query, _options.MaxFilterMatches, cancellationToken))
		{
			List<string> ancestors = GetFolderAncestorKeys(match.Path);

			if (match.NestingParentPath is { } parent)
				ancestors.Add(parent);

			matches.Add(new TreeListFilterMatch<string>(match.Path, ancestors));
		}

		return matches;
	}

	private FileTreeIndex GetOrCreateIndex()
	{
		lock (_syncRoot)
		{
			ObjectDisposedException.ThrowIf(_isDisposed, this);

			return _index ??= new FileTreeIndex(
				RootFolderPath,
				readDirectory: ReadVisibleForIndex,
				pathComparison: _options.PathComparison,
				nesting: _options.Nesting,
				cancellationToken: _lifetime.Token
			);
		}
	}

	private void DropIndex(FileTreeIndex? index = null)
	{
		FileTreeIndex? dropped;

		lock (_syncRoot)
		{
			if (index is not null && !ReferenceEquals(_index, index))
				return;

			dropped = _index;
			_index = null;
		}

		dropped?.Dispose();
	}

	private List<string> GetFolderAncestorKeys(string path)
	{
		List<string> ancestors = [];
		string? current = Path.GetDirectoryName(path);

		while (current is not null && LocalPath.IsFolderOrDescendant(current, RootFolderPath, _options.PathComparison))
		{
			bool isRoot = KeyComparer.Equals(current, RootFolderPath);

			if (!isRoot || _options.ShowRoot)
				ancestors.Add(current);

			if (isRoot)
				break;

			current = Path.GetDirectoryName(current);
		}

		ancestors.Reverse();
		return ancestors;
	}

	// The file that a file nests under, found in the listing of its folder; a name that no rule gives a parent needs no read.
	private string? FindNestingParent(string path)
	{
		if (_options.Nesting is not { } nesting || Path.GetDirectoryName(path) is not { } folder)
			return null;

		string name = Path.GetFileName(path);

		if (nesting.GetParentCandidates(name).Count == 0)
			return null;

		List<string> names = [name];

		foreach (ListedEntry listed in ReadVisibleOrNothing(folder, isDimmed: false))
		{
			if (!listed.Entry.IsDirectory)
				names.Add(listed.Entry.Name);
		}

		return nesting.GetParents(names).TryGetValue(name, out string? parent) ? LocalPath.Normalize(Path.Combine(folder, parent)) : null;
	}

	/// <summary>Starts the watcher of the root folder, so a change made outside the tree reaches it.</summary>
	/// <returns>
	/// How the start ended; a watcher that could not start leaves the tree without live updates until a host calls
	/// this member again, and <see cref="Refresh"/> reloads what changed meanwhile.
	/// </returns>
	/// <remarks>
	/// A watcher that fails later is replaced after a short pause, within a budget of restarts, and
	/// <see cref="FileWatchFailed"/> is raised.
	/// </remarks>
	public FileWatcherStartOutcome StartWatching()
	{
		IFileWatcher watcher;

		lock (_syncRoot)
		{
			if (_isDisposed)
				return FileWatcherStartOutcome.Disposed;

			if (_watcher is not null)
				return FileWatcherStartOutcome.AlreadyRunning;

			watcher = _createWatcher(RootFolderPath, HandleBatchAsync, HandleFileWatchFailed);

			_watcher = watcher;
			_starting = watcher;
		}

		FileWatcherStartResult result = watcher.Start();
		Exception? failureDuringStart = null;
		bool failedDuringStart = false;

		lock (_syncRoot)
		{
			_starting = null;

			// A watcher that did not start is dropped, so a later call can start another instead of finding this dead one.
			if (!result.Succeeded && ReferenceEquals(_watcher, watcher))
			{
				_watcher = null;
			}
			else if (
				result.Succeeded
				&& _failureDuringStart is { } pending
				&& ReferenceEquals(pending.Watcher, watcher)
				&& ReferenceEquals(_watcher, watcher)
			)
			{
				// The watcher failed after it activated and before its start returned, so it is stopped though its start succeeded.
				_watcher = null;

				failedDuringStart = true;
				failureDuringStart = pending.Error;
			}

			_failureDuringStart = null;
		}

		if (!result.Succeeded)
			watcher.Dispose();

		if (failedDuringStart)
			_ = Task.Run(() => RecoverAsync(watcher, failureDuringStart));

		return result.Outcome;
	}

	/// <summary>Reloads a folder, or the whole tree.</summary>
	/// <param name="folderPath">The folder to reload, or <see langword="null"/> to reload everything.</param>
	/// <remarks>
	/// With <see cref="FileTreeSourceOptions.HonorGitIgnore"/> set, a refresh also reads the <c>.gitignore</c>
	/// files again.
	/// </remarks>
	public void Refresh(string? folderPath = null)
	{
		RenewGitIgnore();

		if (folderPath is null)
		{
			DropIndex();
			ReloadRootListing();
		}
		else
		{
			InvalidateFolders([folderPath]);
		}
	}

	/// <summary>
	/// Tells the source that the tree's own operation changed folders, so it reloads them and expects the echo
	/// of the change from the watcher.
	/// </summary>
	/// <param name="folderPaths">The folders whose content changed.</param>
	/// <param name="createdPaths">The items that appeared, of which the watcher reports one creation each.</param>
	/// <param name="deletedPaths">The items that disappeared, of which the watcher reports one deletion each.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="folderPaths"/>, <paramref name="createdPaths"/> or <paramref name="deletedPaths"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The three lists answer different questions and are not checked against each other. Each folder of
	/// <paramref name="folderPaths"/> reloads, and a folder outside the root is ignored. A path of
	/// <paramref name="createdPaths"/> or <paramref name="deletedPaths"/> only names a report of the watcher to expect once,
	/// so a host lists the folder that holds each created or deleted item in <paramref name="folderPaths"/> too, as
	/// <see cref="FoldersChangedEventArgs"/> of a service does.
	/// </para>
	/// <para>
	/// The call knows no moves. An item that moved is reported as a deletion and a creation, so it reloads as a new item and
	/// loses its expand state and selection. <see cref="Follow"/> keeps them, because it reads the move steps of the service
	/// and tells the tree which new key each old key became before it reloads.
	/// </para>
	/// </remarks>
	public void HandleFoldersChanged(IEnumerable<string> folderPaths, IEnumerable<string> createdPaths, IEnumerable<string> deletedPaths)
	{
		ArgumentNullException.ThrowIfNull(folderPaths);
		ArgumentNullException.ThrowIfNull(createdPaths);
		ArgumentNullException.ThrowIfNull(deletedPaths);

		_echo.Expect(createdPaths, deletedPaths);
		InvalidateFolders(folderPaths);
	}

	/// <summary>Follows the operations of a service: its changes reload the folders they touched.</summary>
	/// <param name="service">The service.</param>
	/// <returns>A handle that stops following when disposed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="service"/> is <see langword="null"/>.</exception>
	public IDisposable Follow(FileOperationService service)
	{
		ArgumentNullException.ThrowIfNull(service);

		void Forward(object? sender, FoldersChangedEventArgs e)
		{
			// A moved item keeps its state under its new path, so the tree hears of the move before it reloads the folders.
			foreach (FileOperationStep step in e.Steps)
			{
				if (step is { Kind: FileOperationStepKind.Move, SourcePath: { } source })
					RaiseMoved(source, step.TargetPath);
			}

			HandleFoldersChanged(e.FolderPaths, e.CreatedPaths, e.DeletedPaths);
		}

		service.FoldersChanged += Forward;
		return new Subscription(() => service.FoldersChanged -= Forward);
	}

	/// <summary>Stops the watcher and the index, and cancels the reads of the index in flight.</summary>
	public void Dispose()
	{
		IFileWatcher? watcher;

		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			_isDisposed = true;
			watcher = _watcher;
			_watcher = null;
		}

		if (_options.EntryFilter is { } filter)
			filter.Changed -= HandleEntryFilterChanged;

		watcher?.Dispose();

		_lifetime.Cancel();
		DropIndex();

		_lifetime.Dispose();
	}

	private GitIgnoreFilter? CreateGitIgnore() =>
		_options.HonorGitIgnore ? new GitIgnoreFilter(RootFolderPath, _fileSystem, _options.PathComparison) : null;

	private void RenewGitIgnore()
	{
		if (_options.HonorGitIgnore)
			Volatile.Write(ref _gitIgnore, CreateGitIgnore());
	}

	private void HandleEntryFilterChanged(object? sender, EventArgs e) => ReloadListedFolders();

	// A change of a filter reads the top level again, which a source with no root item holds, and then invalidates each folder that was listed, shallowest
	// first, so the controller reloads the open ones in place and forgets the others. The folders list again on pool threads, as the controller asks.
	private void ReloadListedFolders()
	{
		string[] folders;

		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			folders = [.. _listedFolders.OrderBy(path => path.Length)];

			_listedFolders.Clear();
		}

		DropIndex();
		ReloadRootListing();

		foreach (string folder in folders)
			ItemsChanged?.Invoke(this, new ItemsChangedEventArgs<string>(folder));
	}

	// The watcher calls this under its lock, so the recovery runs on another thread. A watcher whose start fails is not recovered, because
	// StartWatching reports that failure to its caller and a restart would loop. A failure during the start is kept, and the start recovers
	// it on success, since the caller got no failure to act on.
	private void HandleFileWatchFailed(IFileWatcher failed, Exception? error)
	{
		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			if (ReferenceEquals(_starting, failed))
			{
				_failureDuringStart = (failed, error);
				return;
			}

			if (!ReferenceEquals(_watcher, failed))
				return;

			_watcher = null;
		}

		_ = Task.Run(() => RecoverAsync(failed, error));
	}

	private async Task RecoverAsync(IFileWatcher failed, Exception? error)
	{
		failed.Dispose();

		// A watcher that fails again at once would otherwise reload the whole tree in a loop.
		await Task.Delay(s_watcherRestartDelay, _timeProvider).ConfigureAwait(false);

		bool restarts;

		lock (_syncRoot)
		{
			if (_isDisposed)
				return;

			restarts = TryTakeRestart();
		}

		// A watcher that keeps failing is not replaced beyond the budget, so the event is the one report of a watcher that is gone for good.
		FileWatcherStartOutcome? restartOutcome = restarts ? StartWatching() : null;

		// The failed watcher dropped the changes that came after the failure, and nothing reports them, so everything reloads.
		Refresh();

		FileWatchFailed?.Invoke(
			this,
			new FileWatchFailedEventArgs(error ?? new IOException("The file watcher of the tree stopped.")) { RestartOutcome = restartOutcome }
		);
	}

	// Takes one restart of the budget when the window still has room for it. The caller holds the lock.
	private bool TryTakeRestart()
	{
		long now = _timeProvider.GetTimestamp();

		while (_watcherRestarts.Count > 0 && _timeProvider.GetElapsedTime(_watcherRestarts.Peek(), now) >= s_watcherRestartWindow)
			_ = _watcherRestarts.Dequeue();

		if (_watcherRestarts.Count >= MaxWatcherRestartCount)
			return false;

		_watcherRestarts.Enqueue(now);

		return true;
	}

	private FileWatcher CreateFileWatcher(
		string rootFolderPath,
		Func<FileChangeBatch, CancellationToken, Task> dispatchAsync,
		Action<IFileWatcher, Exception?> onWatcherFailed
	)
	{
		return new FileWatcher(
			rootFolderPath,
			dispatchAsync,
			watchSpecifications: [new FileWatchSpecification("*", IncludeSubdirectories: true)],
			onWatcherFailed: (watcher, error) => onWatcherFailed(watcher, error),
			pathComparison: _options.PathComparison
		);
	}

	internal Task HandleBatchAsync(FileChangeBatch batch, CancellationToken cancellationToken)
	{
		HashSet<string> folders = new(KeyComparer);
		bool changesIgnoreRules = false;

		foreach (FileChange change in batch.Changes)
		{
			// An edit of a .gitignore file changes which entries show, though it adds and removes no entry itself.
			changesIgnoreRules |= _options.HonorGitIgnore && IsGitIgnoreFile(change.FilePath);

			if (change.Kind == FileChangeKind.Changed || _echo.TryConsume(change.FilePath, change.Kind))
				continue;

			if (Path.GetDirectoryName(change.FilePath) is { } parent)
				_ = folders.Add(parent);

			// The stock watcher builds its options without renames and the watcher factory is internal, so only a caller inside
			// the package, a test included, hands in a rename; the folder of its old path changes too.
			if (change.Kind == FileChangeKind.Renamed && change.OldFilePath is not null && Path.GetDirectoryName(change.OldFilePath) is { } oldParent)
				_ = folders.Add(oldParent);
		}

		if (changesIgnoreRules)
		{
			RenewGitIgnore();
			ReloadListedFolders();
		}
		else
		{
			InvalidateFolders(folders);
		}

		return Task.CompletedTask;
	}

	private static bool IsGitIgnoreFile(string path) => string.Equals(Path.GetFileName(path), ".gitignore", StringComparison.OrdinalIgnoreCase);

	// The keys below a moved folder are paths, so they all change with it, and the map tells the tree which new key each old key became.
	private void RaiseMoved(string oldPath, string newPath)
	{
		string Map(string key)
		{
			if (KeyComparer.Equals(key, oldPath))
				return newPath;

			if (!LocalPath.IsFolderOrDescendant(key, oldPath, _options.PathComparison))
				return key;

			return LocalPath.Normalize(
				Path.Combine(newPath, key[oldPath.Length..].TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
			);
		}

		ItemsChanged?.Invoke(this, new ItemsChangedEventArgs<string>(oldPath, newPath, Map));
	}

	private void InvalidateFolders(IEnumerable<string> folders)
	{
		HashSet<string> targets = new(KeyComparer);

		foreach (string folder in folders)
		{
			if (!LocalPath.TryNormalize(folder, out string path) || !IsInRoot(path))
				continue;

			_ = targets.Add(path);

			Volatile.Read(ref _index)?.Refresh(path);

			if (_options.CompactFolders && FindListingAboveChain(path) is { } listing)
				_ = targets.Add(listing);
		}

		foreach (string target in targets)
		{
			if (!_options.ShowRoot && KeyComparer.Equals(target, RootFolderPath))
				ReloadRootListing();
			else
				ItemsChanged?.Invoke(this, new ItemsChangedEventArgs<string>(target));
		}
	}

	// The top-level listing has no key, so its change is a reset; the listing is read here, on the thread of the change, for the controller to find.
	private void ReloadRootListing()
	{
		if (!_options.ShowRoot)
		{
			IReadOnlyList<FileTreeItem> loaded = Map(ReadVisibleOrNothing(RootFolderPath, isDimmed: false));

			lock (_syncRoot)
				_rootListing = loaded;
		}

		ItemsChanged?.Invoke(this, new ItemsChangedEventArgs<string>());
	}

	// A change in a folder can start or end a compact chain, and the row that holds the folder is keyed by the deepest folder of its chain. The
	// listing that changes is the folder above the top of the chain, which is found by walking up while a folder holds only the folder below.
	private string? FindListingAboveChain(string folderPath)
	{
		string current = folderPath;

		while (!KeyComparer.Equals(current, RootFolderPath) && Path.GetDirectoryName(current) is { } parent && IsInRoot(parent))
		{
			if (KeyComparer.Equals(parent, RootFolderPath) || !HoldsOnly(parent, current))
				return parent;

			current = parent;
		}

		return null;
	}

	private bool HoldsOnly(string folderPath, string childFolderPath)
	{
		return ReadVisibleOrNothing(folderPath, isDimmed: false) is [{ Entry.IsDirectory: true } only]
			&& KeyComparer.Equals(only.Entry.FilePath, childFolderPath);
	}

	private bool IsInRoot(string path) => LocalPath.IsFolderOrDescendant(path, RootFolderPath, _options.PathComparison);

	// An entry that the entry filter dims, and every entry below a dimmed folder, reads as dimmed.
	private List<ListedEntry> ReadVisible(string folderPath, bool isDimmed)
	{
		List<ListedEntry> visible = [];

		foreach (FileTreeEntry entry in _fileSystem.ReadDirectory(folderPath))
		{
			FileTreeEntryVisibility visibility = Judge(entry);

			if (visibility != FileTreeEntryVisibility.Hidden)
				visible.Add(new ListedEntry(entry, isDimmed || visibility == FileTreeEntryVisibility.Dimmed));
		}

		visible.Sort(CompareEntries);
		return visible;
	}

	// A folder that an operation removed is reloaded before its parent drops it, so it lists nothing instead of failing.
	private List<ListedEntry> ReadVisibleOrEmpty(string folderPath, bool isDimmed)
	{
		try
		{
			return ReadVisible(folderPath, isDimmed);
		}
		catch (DirectoryNotFoundException)
		{
			return [];
		}
	}

	// The index tells a folder that is gone, which it forgets, from one that is empty or cannot be read.
	private List<FileTreeEntry>? ReadVisibleForIndex(string folderPath)
	{
		try
		{
			return [.. ReadVisible(folderPath, isDimmed: false).Select(listed => listed.Entry)];
		}
		catch (DirectoryNotFoundException)
		{
			return null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return [];
		}
	}

	private List<ListedEntry> ReadVisibleOrNothing(string folderPath, bool isDimmed)
	{
		try
		{
			return ReadVisible(folderPath, isDimmed);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return [];
		}
	}

	// The globs and the ignore rules hide an entry first, and the filter of the host judges what they leave.
	private FileTreeEntryVisibility Judge(FileTreeEntry entry)
	{
		bool isInRoot = LocalPath.TryGetRelativePathWithSlashes(
			normalizedPath: entry.FilePath,
			normalizedFolder: RootFolderPath,
			pathComparison: _options.PathComparison,
			relativePath: out string relative
		);

		if (isInRoot && _pathFilter?.Matches(relative) == true)
			return FileTreeEntryVisibility.Hidden;

		if (Volatile.Read(ref _gitIgnore)?.Excludes(entry.FilePath, entry.IsDirectory) == true)
			return FileTreeEntryVisibility.Hidden;

		return isInRoot && _options.EntryFilter is { } filter ? filter.GetVisibility(entry, relative) : FileTreeEntryVisibility.Shown;
	}

	private static int CompareEntries(ListedEntry left, ListedEntry right)
	{
		if (left.Entry.IsDirectory != right.Entry.IsDirectory)
			return left.Entry.IsDirectory ? -1 : 1;

		int byName = string.Compare(left.Entry.Name, right.Entry.Name, StringComparison.OrdinalIgnoreCase);
		return byName != 0 ? byName : string.CompareOrdinal(left.Entry.Name, right.Entry.Name);
	}

	private List<FileTreeItem> Map(List<ListedEntry> entries)
	{
		IReadOnlyDictionary<string, string> parents = GetNestingParents(entries);
		Dictionary<string, List<FileTreeItem>> nested = new(StringComparer.Ordinal);
		List<FileTreeItem> items = new(entries.Count);

		foreach (ListedEntry listed in entries)
		{
			FileTreeEntry entry = listed.Entry;

			if (!entry.IsDirectory && parents.TryGetValue(entry.Name, out string? parent))
			{
				if (!nested.TryGetValue(parent, out List<FileTreeItem>? under))
					nested[parent] = under = [];

				under.Add(new FileTreeItem(entry.FilePath, entry.Name, IsDirectory: false) { IsDimmed = listed.IsDimmed });
			}
			else
			{
				items.Add(
					entry.IsDirectory && _options.CompactFolders
						? CompactFolder(listed)
						: new FileTreeItem(entry.FilePath, entry.Name, entry.IsDirectory) { IsDimmed = listed.IsDimmed }
				);
			}
		}

		for (int index = 0; index < items.Count && nested.Count > 0; index++)
		{
			if (!items[index].IsDirectory && nested.TryGetValue(items[index].Name, out List<FileTreeItem>? under))
				items[index] = items[index] with { NestedItems = under };
		}

		return items;
	}

	// The files that nest, by name, each with the name of the file it goes under.
	private IReadOnlyDictionary<string, string> GetNestingParents(List<ListedEntry> entries)
	{
		if (_options.Nesting is not { } nesting)
			return s_noParents;

		return nesting.GetParents([.. entries.Where(listed => !listed.Entry.IsDirectory).Select(listed => listed.Entry.Name)]);
	}

	// Follows the folders that each hold exactly one folder, so the chain shows as one row keyed by its deepest folder.
	private FileTreeItem CompactFolder(ListedEntry start)
	{
		List<string> names = [start.Entry.Name];
		List<string> paths = [start.Entry.FilePath];

		ListedEntry current = start;

		while (true)
		{
			List<ListedEntry> inner = ReadVisibleOrNothing(current.Entry.FilePath, current.IsDimmed);

			if (inner is not [{ Entry.IsDirectory: true } only])
				break;

			current = only;

			names.Add(only.Entry.Name);
			paths.Add(only.Entry.FilePath);
		}

		return names.Count == 1
			? new FileTreeItem(start.Entry.FilePath, start.Entry.Name, IsDirectory: true) { IsDimmed = start.IsDimmed }
			: new FileTreeItem(current.Entry.FilePath, current.Entry.Name, IsDirectory: true)
			{
				SegmentNames = names,
				SegmentPaths = paths,
				IsDimmed = current.IsDimmed,
			};
	}

	private readonly record struct ListedEntry(FileTreeEntry Entry, bool IsDimmed);

	private sealed class Subscription(Action detach) : IDisposable
	{
		/// <summary>Stops the subscription.</summary>
		public void Dispose() => detach();
	}
}
