using Microsoft.Extensions.Logging;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.FileWatching;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.Toolkit.QuickPick.Files;

/// <summary>
/// Lists the files below the root folders in the quick-pick mode that has no prefix, and opens the file the user picks.
/// </summary>
/// <remarks>
/// <para>
/// Each file shows by its name, with its folder below its root as the description, and the mode
/// matches a query as a path. Two groups are listed, whatever the query: <c>recently opened</c> holds the files
/// the user picked before, in the order of use, and the open documents of the host, and <c>file results</c> holds
/// the other files.
/// </para>
/// <para>
/// The first query walks the roots on a pool thread, so the first list can take a moment
/// while the query reports a busy state. After that, the list follows a file watcher per root, and a query never walks.
/// <see cref="ItemsChanged"/> makes a <see cref="QuickPickController"/> refresh while this mode is open, so the host
/// wires nothing. The list holds at most <see cref="FileQuickPickOptions.MaxFiles"/> files.
/// </para>
/// <para>
/// The provider is thread-safe apart from what <see cref="IQuickPickProvider"/> asks of the dispatcher thread.
/// A query that is still running when the provider is disposed ends as canceled, so dispose the provider when the host
/// closes the quick pick for good, which stops the watchers.
/// </para>
/// <para>
/// The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/QuickPickPaletteGuide.md#files">quick pick palette guide</see>
/// owns the rest: position suffixes, open documents, watcher recovery and globs.
/// </para>
/// </remarks>
public sealed class FileQuickPickProvider : IQuickPickProvider, IDisposable
{
	private static readonly char[] s_nameSeparators = [':', '#'];

	private readonly FileListTracker _tracker;
	private readonly Func<FileOpenRequest, CancellationToken, Task> _openFileAsync;
	private readonly Func<IReadOnlyList<OpenTabDescriptor>>? _listOpenTabs;
	private readonly FileQuickPickOptions _options;
	private readonly Action<Exception> _reportFault;

	/// <param name="rootFolderPaths">
	/// The root folders, as absolute paths. A path that is not a folder lists no files.
	/// </param>
	/// <param name="pathComparison">
	/// The comparison that decides which paths are one file and how a glob's casing reads.
	/// Pass the <see cref="DocumentIdentityPolicy.DefaultPathComparison"/> of the document store's identity policy, so
	/// the list and the documents cannot disagree about which paths are one file.
	/// </param>
	/// <param name="openFileAsync">
	/// Opens a file, with the line and column typed after its name,
	/// when the user accepts it. It runs on the dispatcher thread.
	/// </param>
	/// <param name="listOpenTabs">
	/// Lists the open documents of the host, which the mode shows first and marks when they have unsaved changes,
	/// or <see langword="null"/> for a host that lists none. It runs on the dispatcher thread.
	/// </param>
	/// <param name="options">The options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">
	/// Receives the diagnostics of the default factory's watchers, such as a start,
	/// a root that cannot be watched, and a recovered failure; or <see langword="null"/> to log none. A host that sets
	/// <see cref="FileQuickPickOptions.CreateWatcher"/> passes a logger to its own watchers.
	/// </param>
	/// <param name="reportFault">
	/// Receives each contained failure,
	/// from a watcher, a folder walk, a handler of <see cref="FilesChanged"/>, or <paramref name="listOpenTabs"/>.
	/// It must not throw. It runs on the thread that met the failure, which is a pool thread for a watcher,
	/// a walk or a handler, and the dispatcher thread for <paramref name="listOpenTabs"/>, so it touches no UI;
	/// a <see langword="null"/> value drops the failures.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rootFolderPaths"/> or <paramref name="openFileAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// A root is <see langword="null"/>, empty, not an absolute path, or listed twice.
	/// </exception>
	/// <remarks>
	/// Construction does no I/O and starts no watcher; the first query walks the roots and starts the watchers.
	/// A host that offers the mode before the user opens the quick pick pays nothing until then, so it needs no
	/// lazy wrapper of its own.
	/// </remarks>
	public FileQuickPickProvider(
		IReadOnlyList<string> rootFolderPaths,
		LocalPathComparisonPolicy pathComparison,
		Func<FileOpenRequest, CancellationToken, Task> openFileAsync,
		Func<IReadOnlyList<OpenTabDescriptor>>? listOpenTabs = null,
		FileQuickPickOptions? options = null,
		ILogger? logger = null,
		Action<Exception>? reportFault = null
	)
		: this(
			tracker: CreateTracker(
				rootFolderPaths: rootFolderPaths ?? throw new ArgumentNullException(nameof(rootFolderPaths)),
				pathComparison,
				options: options ?? FileQuickPickOptions.Default,
				logger,
				reportFault: reportFault ?? Ignore
			),

			openFileAsync: openFileAsync ?? throw new ArgumentNullException(nameof(openFileAsync)),
			listOpenTabs,
			options: options ?? FileQuickPickOptions.Default,
			reportFault: reportFault ?? Ignore
		) { }

	/// <param name="tracker">The list of files, which a test builds over a substituted file system and watcher.</param>
	/// <param name="openFileAsync">Opens a file.</param>
	/// <param name="listOpenTabs">Lists the open documents of the host, or <see langword="null"/> for none.</param>
	/// <param name="options">The options.</param>
	/// <param name="reportFault">Receives each failure the provider contained.</param>
	internal FileQuickPickProvider(
		FileListTracker tracker,
		Func<FileOpenRequest, CancellationToken, Task> openFileAsync,
		Func<IReadOnlyList<OpenTabDescriptor>>? listOpenTabs,
		FileQuickPickOptions options,
		Action<Exception> reportFault
	)
	{
		RecentGroup = new QuickPickGroup("recent", options.RecentGroupLabel) { Order = 0 };

		_tracker = tracker;
		_openFileAsync = openFileAsync;
		_listOpenTabs = listOpenTabs;
		_options = options;
		_reportFault = reportFault;

		_tracker.Changed += (_, _) => RaiseChanged();
	}

	/// <summary>
	/// Raised on a pool thread after a file or folder was created, deleted or moved, or after the roots
	/// were walked again.
	/// </summary>
	/// <remarks>
	/// A <see cref="QuickPickController"/> needs no handler: it refreshes through <see cref="ItemsChanged"/>, which
	/// is raised with this event, and keeps the active item when the new list still holds it.
	/// A host that reacts to a change of the files in another way subscribes here. A handler that throws is contained
	/// and reported, and does not keep <see cref="ItemsChanged"/> from being raised.
	/// </remarks>
	public event EventHandler? FilesChanged;

	/// <inheritdoc/>
	/// <remarks>
	/// Raised on a pool thread together with <see cref="FilesChanged"/>, before it. A handler that throws is
	/// contained and reported.
	/// </remarks>
	public event EventHandler? ItemsChanged;

	/// <inheritdoc/>
	public string Prefix => string.Empty;

	/// <inheritdoc/>
	public string Name => _options.Name;

	/// <inheritdoc/>
	public string Placeholder => _options.Placeholder;

	/// <inheritdoc/>
	public QuickPickFilterMode FilterMode => QuickPickFilterMode.Path;

	/// <inheritdoc/>
	public QuickPickGroup? RecentGroup { get; }

	/// <inheritdoc/>
	public string EmptyText => _options.EmptyText;

	/// <inheritdoc/>
	public string GetFilterText(string query)
	{
		ArgumentNullException.ThrowIfNull(query);
		return SplitQuery(query).Name;
	}

	/// <inheritdoc/>
	/// <exception cref="ObjectDisposedException">The provider was disposed before the call.</exception>
	/// <exception cref="OperationCanceledException">The provider was disposed while the query ran.</exception>
	public Task<IReadOnlyList<QuickPickItem>> GetItemsAsync(QuickPickRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		// The open documents belong to the UI thread, so they are read here, before the work moves to a pool thread.
		IReadOnlyList<OpenTabDescriptor> tabs = _listOpenTabs is null
			? []
			: CallbackContainment.RunOrDefault<IReadOnlyList<OpenTabDescriptor>>(_listOpenTabs, [], _reportFault) ?? [];

		// The recently opened paths of the host belong to the UI thread as well.
		IReadOnlyList<string> recentlyOpenedPaths = _options.GetRecentlyOpenedPaths is null
			? []
			: CallbackContainment.RunOrDefault<IReadOnlyList<string>>(_options.GetRecentlyOpenedPaths, [], _reportFault) ?? [];

		return GetItemsCoreAsync(recentKeys: request.RecentKeys, recentlyOpenedPaths, tabs, cancellationToken);
	}

	/// <inheritdoc/>
	public Task AcceptAsync(QuickPickAcceptRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		(_, LineColumnQuery? position) = SplitQuery(request.Query);

		return _openFileAsync(
			new FileOpenRequest(request.Item.Key, position) { OpenToSide = request.OpenToSide },
			cancellationToken
		);
	}

	/// <summary>Stops the file watchers and empties the list.</summary>
	public void Dispose() => _tracker.Dispose();

	private static void Ignore(Exception exception) { }

	// Each event contains its own handler failure, so a handler of FilesChanged that throws cannot keep the controller from refreshing.
	private void RaiseChanged()
	{
		CallbackContainment.TryRun(() => ItemsChanged?.Invoke(this, EventArgs.Empty), _reportFault);
		CallbackContainment.TryRun(() => FilesChanged?.Invoke(this, EventArgs.Empty), _reportFault);
	}

	private static FileListTracker CreateTracker(
		IReadOnlyList<string> rootFolderPaths,
		LocalPathComparisonPolicy pathComparison,
		FileQuickPickOptions options,
		ILogger? logger,
		Action<Exception> reportFault
	)
	{
		IFileTreeFileSystem fileSystem = options.FileSystem ?? LocalFileTreeFileSystem.Instance;

		return new FileListTracker(
			rootFolderPaths,
			filter: new PathGlobFilter(options.ExcludeGlobs, pathComparison),
			maxFiles: options.MaxFiles,

			createWatcher: options.CreateWatcher
				?? (
					(rootFolderPath, dispatchAsync, onWatcherFailed) =>
						new FileWatcher(
							rootFolderPath: rootFolderPath,
							dispatchAsync,
							watchSpecifications: [new FileWatchSpecification("*", IncludeSubdirectories: true)],
							onWatcherFailed: (watcher, exception) => onWatcherFailed(watcher, exception),
							pathComparison: pathComparison,
							logger: logger
						)
				),

			enumerate: (folderPath, rootFolderPath, filter, gitIgnore, entryFilter, cancellationToken) =>
				FileTreeWalker.EnumerateFiles(folderPath, rootFolderPath, filter, fileSystem, gitIgnore, entryFilter, cancellationToken),

			fileSystem,
			honorsGitIgnore: options.HonorGitIgnore,
			entryFilter: options.EntryFilter,
			pathComparison,
			fileGroup: new QuickPickGroup("files", options.FileGroupLabel) { Order = 1 },
			timeProvider: TimeProvider.System,
			reportFault
		);
	}

	// Splits a query into the file name part and the position typed after it, as in file.cs:12, file.cs:12:5, file.cs#12,5 or file.cs:-3.
	// The name ends at the first ':' or '#' whose tail LineColumnQuery reads as a position, so a path with a drive letter keeps its colon.
	private static (string Name, LineColumnQuery? Position) SplitQuery(string query)
	{
		// A trailing separator is a position that is still being typed, so the text before it is read as it is, however many there are.
		int end = query.Length;
		int nameEnd = end;

		while (end > 0 && (char.IsWhiteSpace(query[end - 1]) || query[end - 1] is ':' or '#'))
		{
			end--;

			if (query[end] is ':' or '#')
				nameEnd = end;
		}

		string trimmed = query[..end];

		for (int separator = trimmed.IndexOfAny(s_nameSeparators); separator >= 0; separator = trimmed.IndexOfAny(s_nameSeparators, separator + 1))
		{
			if (LineColumnQuery.TryParse(trimmed[(separator + 1)..], out LineColumnQuery position))
				return (trimmed[..separator], position);
		}

		return (query[..nameEnd], null);
	}

	private async Task<IReadOnlyList<QuickPickItem>> GetItemsCoreAsync(
		IReadOnlyList<string> recentKeys,
		IReadOnlyList<string> recentlyOpenedPaths,
		IReadOnlyList<OpenTabDescriptor> tabs,
		CancellationToken cancellationToken
	)
	{
		await _tracker.EnsureStartedAsync(cancellationToken).ConfigureAwait(false);

		// The wait ends on the dispatcher thread when the first walk is over already, so the work on the whole list moves to a pool thread.
		IReadOnlyList<QuickPickItem> items = await Task.Run(
				() => Arrange(snapshot: _tracker.Capture(), recentKeys, recentlyOpenedPaths, tabs, cancellationToken),
				cancellationToken
			)
			.ConfigureAwait(false);

		_tracker.ThrowIfStopped();

		return items;
	}

	// Puts the recently picked files, the recently opened paths of the host and the open documents first, as their own group, and leaves
	// the other files in the order of the list.
	private IReadOnlyList<QuickPickItem> Arrange(
		FileListSnapshot snapshot,
		IReadOnlyList<string> recentKeys,
		IReadOnlyList<string> recentlyOpenedPaths,
		IReadOnlyList<OpenTabDescriptor> tabs,
		CancellationToken cancellationToken
	)
	{
		StringComparer comparer = _tracker.PathComparison.Comparer;
		Dictionary<string, OpenTabDescriptor> openByPath = new(comparer);
		HashSet<string> seen = new(comparer);
		HashSet<int> recentIndexes = [];
		List<QuickPickItem> recent = [];

		foreach (OpenTabDescriptor tab in tabs)
		{
			if (tab?.DocumentUri.LocalPath is { } path)
				openByPath.TryAdd(path, tab);
		}

		void AddRecent(string path)
		{
			if (!seen.Add(path))
				return;

			openByPath.TryGetValue(path, out OpenTabDescriptor? tab);

			bool isDirty = tab?.IsDirty == true;

			string? unsavedText = isDirty ? _options.UnsavedText : null;
			string? iconKey = isDirty ? OpenTabDescriptor.UnsavedIconKey : null;

			if (snapshot.IndexByPath.TryGetValue(path, out int index))
			{
				recentIndexes.Add(index);
				recent.Add(snapshot.Items[index] with { Group = RecentGroup, TrailingText = unsavedText, IconKey = iconKey });
			}
			else if (tab is not null)
			{
				recent.Add(ItemOfOpenTab(path, tab, unsavedText, iconKey));
			}
		}

		foreach (string key in recentKeys)
			AddRecent(Normalize(key));

		// The hook lists from the oldest to the newest, and the group lists the newest first.
		for (int index = recentlyOpenedPaths.Count - 1; index >= 0; index--)
		{
			if (recentlyOpenedPaths[index] is { } path)
				AddRecent(Normalize(path));
		}

		foreach (OpenTabDescriptor tab in tabs)
		{
			if (tab?.DocumentUri.LocalPath is { } path)
				AddRecent(path);
		}

		if (recent.Count == 0)
			return snapshot.Items;

		List<QuickPickItem> items = new(snapshot.Items.Length);

		items.AddRange(recent);

		for (int index = 0; index < snapshot.Items.Length; index++)
		{
			if ((index & 0x3FF) == 0)
				cancellationToken.ThrowIfCancellationRequested();

			if (!recentIndexes.Contains(index))
				items.Add(snapshot.Items[index]);
		}

		return items;
	}

	// A document outside the roots, or one that no walk met, is listed by its own path.
	private QuickPickItem ItemOfOpenTab(string path, OpenTabDescriptor tab, string? unsavedText, string? iconKey)
	{
		string name = Path.GetFileName(path);
		string folder = Path.GetDirectoryName(path) ?? string.Empty;

		return new QuickPickItem(path, name.Length == 0 ? tab.Title : name)
		{
			Description = folder.Length == 0 ? null : folder,
			Group = RecentGroup,
			TrailingText = unsavedText,
			IconKey = iconKey,
		};
	}

	// A recent key that is not a fully qualified local path stays as it is and matches no file.
	private static string Normalize(string id) => LocalPath.TryNormalize(id, out string normalized) ? normalized : id;
}
