using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Forwards the external workspace changes that the watch supervisors deliver to the language server, and applies each forwarded change
/// to the tracked snapshot of the root that owns its path.
/// </summary>
/// <remarks>
/// Per-root watcher lifecycle, snapshot capture, and recovery reconciliation are delegated to the watch supervisors,
/// and a path is normally forwarded only by the supervisor that owns it (longest prefix wins when roots nest). The dispatcher hands
/// the changes to a shared change forwarder, which sends them through the change sender. Change buffering is reserved for recoverable
/// connection or startup gaps after a client exists, and an empty watch-specification list disables workspace watching entirely. The rationale lives
/// in the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderInternals.md">provider internals guide</see>.
/// </remarks>
internal sealed class WorkspaceChangeDispatcher : IDisposable, IWorkspaceWatchRestorer
{
	private readonly ILogger _logger;

	private readonly string _providerDisplayName;
	private readonly string _workspaceRootsDisplayText;

	private readonly ILanguageServerClient? _client;

	private readonly ProviderLifetime _disposal;

	private readonly WorkspaceChangeSender _sender;

	private readonly DocumentUriComparer _pathComparer;
	private readonly WorkspaceChangeForwarder _workspaceChangeForwarder;
	private readonly WorkspaceChangeDispatcherContext _context;
	private readonly Action<Task, string> _observeBackgroundTask;
	private readonly object _rootsGate = new();

	// The watch of every root. A root that joins or leaves replaces the array, so a reader iterates the array it read without a lock.
	private RootWatchState[] _roots;

	// Set once the roots were started, so a root that joins afterwards starts at once instead of waiting for a restart of the provider.
	private bool _watchingStarted;

	/// <param name="context">The dispatcher context: workspace roots, watch specifications, watcher factory, change sender, and log identity.</param>
	internal WorkspaceChangeDispatcher(WorkspaceChangeDispatcherContext context)
	{
		_logger = context.Logger;
		_pathComparer = context.Options.DocumentIdentity.Comparer;

		_providerDisplayName = context.ProviderDisplayName;
		_workspaceRootsDisplayText = context.WorkspaceRootsDisplayText;
		_sender = context.Sender;
		_client = context.Owner.Client;
		_disposal = context.Owner.Disposal;
		_observeBackgroundTask = context.ObserveBackgroundTask;
		_context = context;

		// An empty specification list disables workspace watching: no watch supervisor is created, no snapshot is
		// tracked, and no replay is produced. A language package that needs no watching passes an empty list
		// to the provider constructor.
		_roots = context.WatchSpecifications.Count == 0 ? [] : [.. context.WorkspaceRootDirectoryPaths.Select(CreateRootWatch)];

		_workspaceChangeForwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				// Buffering covers recoverable connection/startup gaps only (see the type remarks).
				CanForwardAccessor: () => _client is not null && !_disposal.IsDisposed,
				Disposal: _disposal,
				EnsureConnectionStartedAsync: context.Owner.EnsureConnectionStartedAsync,
				LogForwardingFailure,
				ReportOverflow: RequestRescanOfOwningRoots,
				Options: context.Options
			)
		);

		if (_client is not null)
			_client.WorkspaceFoldersChanged += HandleWorkspaceFoldersChanged;
	}

	/// <summary>The normalized paths of the roots the dispatcher watches now.</summary>
	internal IReadOnlyList<string> RootPaths => [.. Volatile.Read(ref _roots).Select(static root => root.Supervisor.RootFolderPath)];

	/// <inheritdoc/>
	public async Task RestoreWorkspaceWatchingAsync(CancellationToken cancellationToken)
	{
		await EnsureWorkspaceFileWatcherStartedAsync(cancellationToken).ConfigureAwait(false);
		await ReplayBufferedWorkspaceChangesAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Starts the external workspace watcher of every root when the language-server client is available and captures each root's recovery
	/// baseline snapshot.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the baseline captures.</param>
	/// <remarks>
	/// A canceled token stops at the root being captured, and a later call starts the roots that were not reached.
	/// </remarks>
	internal async Task EnsureWorkspaceFileWatcherStartedAsync(CancellationToken cancellationToken)
	{
		Volatile.Write(ref _watchingStarted, true);

		foreach (RootWatchState root in Volatile.Read(ref _roots))
			await root.Supervisor.EnsureWatcherStartedAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Forwards a coalesced batch of already-normalized external workspace changes to the language server.</summary>
	/// <remarks>
	/// <para>
	/// Batch entries are already normalized local paths: the workspace watcher and the snapshot tracker normalize every path
	/// before queuing it, so the batch is not re-normalized here.
	/// </para>
	/// <para>
	/// A path is forwarded when its owning supervisor is the delivering supervisor (longest prefix wins when roots nest), so overlapping watchers
	/// produce one notification: the outer root's watcher observes a nested root's subtree too, but the nested root's own watcher is the single
	/// forwarder for its paths.
	/// </para>
	/// <para>
	/// A non-owned path is still forwarded and tracked while the owning supervisor's workspace
	/// file watcher is inactive - not started yet, or being recovered - so a root that is temporarily unwatched stays covered by the delivering
	/// watcher instead of losing its changes. Once the owning supervisor's watcher is active again, its recovery reconciliation owns
	/// the missed-change detection. A path outside every root is forwarded as delivered.
	/// </para>
	/// </remarks>
	internal async Task DispatchWorkspaceChangesAsync(
		FileWatchSupervisor deliveringSupervisor,
		FileChangeBatch batch,
		CancellationToken cancellationToken
	)
	{
		if (_client is null || _disposal.IsDisposed || batch.Count == 0)
			return;

		var changes = new List<FileChange>(batch.Count);

		foreach ((string path, FileChangeKind kind) in batch.Entries)
		{
			FileWatchSupervisor? owningSupervisor = FindOwningSupervisor(path);

			if (owningSupervisor is not null && !ReferenceEquals(owningSupervisor, deliveringSupervisor) && owningSupervisor.IsWatcherActive)
				continue;

			changes.Add(new FileChange(path, kind));
		}

		if (changes.Count == 0)
			return;

		bool forwarded = await _workspaceChangeForwarder.DispatchAsync(changes, _sender.SendAsync, cancellationToken).ConfigureAwait(false);

		if (forwarded)
			ApplyTrackedChangesToOwningSupervisors(changes);
	}

	/// <summary>Replays any buffered workspace changes once the language server is ready again.</summary>
	/// <param name="cancellationToken">A token that can cancel the replay operation.</param>
	internal async Task ReplayBufferedWorkspaceChangesAsync(CancellationToken cancellationToken)
	{
		if (_client is null || _disposal.IsDisposed)
			return;

		StartRequestedRescans();

		IReadOnlyList<FileChange> replayedChanges = await _workspaceChangeForwarder
			.ReplayBufferedAsync(_sender.SendAsync, cancellationToken)
			.ConfigureAwait(false);

		if (replayedChanges.Count > 0)
			ApplyTrackedChangesToOwningSupervisors(replayedChanges);
	}

	/// <summary>Disposes every root's watch supervisor and any buffered forwarding state.</summary>
	public void Dispose()
	{
		// Disposal-order invariant: every watcher and the forwarding buffer are stopped before the owner
		// disposes the language-server client, so a queued dispatch never observes a half-disposed
		// connection. The dispatcher is always disposed before the provider's client.
		if (_client is not null)
			_client.WorkspaceFoldersChanged -= HandleWorkspaceFoldersChanged;

		RootWatchState[] roots;

		lock (_rootsGate)
		{
			roots = _roots;
			_roots = [];
		}

		foreach (RootWatchState root in roots)
			root.Supervisor.Dispose();

		_workspaceChangeForwarder.Dispose();
	}

	/// <summary>Applies forwarded changes to the tracked snapshot of the supervisor that owns each path.</summary>
	/// <param name="changes">The normalized forwarded changes.</param>
	/// <remarks>
	/// Roots may nest; the longest matching root wins, so a nested subtree's changes are applied to its own supervisor even when they arrive
	/// through the outer root's watcher.
	/// </remarks>
	private void ApplyTrackedChangesToOwningSupervisors(IReadOnlyList<FileChange> changes)
	{
		Dictionary<FileWatchSupervisor, List<FileChange>>? ownedChanges = null;
		int rootCount = Volatile.Read(ref _roots).Length;

		for (int i = 0; i < changes.Count; i++)
		{
			FileChange change = changes[i];
			FileWatchSupervisor? owningSupervisor = FindOwningSupervisor(change.FilePath);

			if (owningSupervisor is null)
				continue;

			ownedChanges ??= new Dictionary<FileWatchSupervisor, List<FileChange>>(rootCount);

			if (!ownedChanges.TryGetValue(owningSupervisor, out List<FileChange>? supervisorChanges))
			{
				supervisorChanges = [];
				ownedChanges.Add(owningSupervisor, supervisorChanges);
			}

			supervisorChanges.Add(change);
		}

		if (ownedChanges is null)
			return;

		foreach ((FileWatchSupervisor supervisor, List<FileChange> supervisorChanges) in ownedChanges)
			supervisor.ApplyTrackedChanges(supervisorChanges);
	}

	/// <summary>Logs a batch that the forwarder could not deliver, at the level its fate calls for.</summary>
	/// <param name="failure">The failure with the context of its batch.</param>
	private void LogForwardingFailure(WorkspaceChangeForwardingFailure failure)
	{
		string firstPath = string.IsNullOrWhiteSpace(failure.FirstPath) ? "<unknown>" : failure.FirstPath;

		if (failure.WasDropped)
		{
			_logger.LogWarning(
				failure.Exception,
				"Dropped {BatchCount} {DisplayName} workspace change(s) for '{Workspace}' after an unexpected forwarding failure. First path: '{FirstPath}'.",
				failure.BatchCount,
				_providerDisplayName,
				_workspaceRootsDisplayText,
				firstPath
			);
		}
		else
		{
			_logger.LogDebug(
				failure.Exception,
				"Failed to forward {BatchCount} {DisplayName} workspace change(s) for '{Workspace}' starting at '{FirstPath}'; the batch was buffered for replay.",
				failure.BatchCount,
				_providerDisplayName,
				_workspaceRootsDisplayText,
				firstPath
			);
		}
	}

	/// <summary>Flags the root of each collapsed change for a rescan before the next replay.</summary>
	/// <param name="changes">The buffered changes the forwarder collapsed past its path limit.</param>
	/// <remarks>
	/// A rescan forwards what the root's tracked snapshot lacks, so it recovers every collapsed change of the root; a change outside every root
	/// has no snapshot to recover it from and is dropped.
	/// </remarks>
	private void RequestRescanOfOwningRoots(IReadOnlyList<FileChange> changes)
	{
		int droppedCount = 0;

		for (int i = 0; i < changes.Count; i++)
		{
			if (FindOwningRoot(changes[i].FilePath) is { } owningRoot)
				owningRoot.RequestRescan();
			else
				droppedCount++;
		}

		_logger.LogWarning(
			"Collapsed {Count} buffered {DisplayName} workspace change(s) for '{Workspace}' into a rescan of their roots; {DroppedCount} outside every root were dropped.",
			changes.Count,
			_providerDisplayName,
			_workspaceRootsDisplayText,
			droppedCount
		);
	}

	/// <summary>Starts a rescan of each root whose buffered changes were collapsed, so the server learns what the collapse dropped.</summary>
	/// <remarks>
	/// A rescan dispatches through the forwarder, which ensures the connection is started; the replay can run under the startup lock, so each rescan
	/// runs in the background instead of being awaited there. A rescan outlives the replay that started it, so only disposal cancels it.
	/// </remarks>
	private void StartRequestedRescans()
	{
		foreach (RootWatchState root in Volatile.Read(ref _roots))
		{
			if (root.TakeRescanRequest())
				_observeBackgroundTask(root.Supervisor.RescanAsync(_disposal.Token), $"{_providerDisplayName} workspace rescan");
		}
	}

	/// <summary>Finds the supervisor that owns a normalized path: the supervisor whose root is the longest prefix of the path.</summary>
	/// <param name="normalizedPath">The normalized path to route.</param>
	/// <returns>The owning supervisor, or <see langword="null"/> when no root contains the path.</returns>
	private FileWatchSupervisor? FindOwningSupervisor(string normalizedPath) => FindOwningRoot(normalizedPath)?.Supervisor;

	/// <summary>Finds the root that owns a normalized path: the root whose folder is the longest prefix of the path.</summary>
	/// <param name="normalizedPath">The normalized path to route.</param>
	/// <returns>The owning root, or <see langword="null"/> when no root contains the path.</returns>
	private RootWatchState? FindOwningRoot(string normalizedPath)
	{
		RootWatchState? owningRoot = null;
		int longestRootLength = -1;

		foreach (RootWatchState root in Volatile.Read(ref _roots))
		{
			string rootFolderPath = root.Supervisor.RootFolderPath;

			if (rootFolderPath.Length > longestRootLength && _pathComparer.IsDirectoryOrDescendant(normalizedPath, rootFolderPath))
			{
				owningRoot = root;
				longestRootLength = rootFolderPath.Length;
			}
		}

		return owningRoot;
	}

	/// <summary>
	/// Follows the workspace folders of the client: starts the watch of a folder that joined and disposes the watch of one that left.
	/// </summary>
	/// <param name="sender">The client.</param>
	/// <param name="change">The change of the folders.</param>
	/// <remarks>
	/// The handler returns at once. A watch that joins after the roots started starts in the background, because capturing its baseline snapshot
	/// takes as long as the folder is large. Watching that the specification list disabled stays disabled.
	/// </remarks>
	private void HandleWorkspaceFoldersChanged(object? sender, WorkspaceFoldersChangedEventArgs change)
	{
		if (_disposal.IsDisposed || _context.WatchSpecifications.Count == 0)
			return;

		foreach (string removedPath in change.RemovedPaths)
			RemoveRoot(removedPath);

		foreach (string addedPath in change.AddedPaths)
			AddRoot(addedPath);
	}

	private void AddRoot(string normalizedPath)
	{
		RootWatchState root;

		lock (_rootsGate)
		{
			if (_disposal.IsDisposed || IndexOfRoot(_roots, normalizedPath) >= 0)
				return;

			root = CreateRootWatch(normalizedPath);
			_roots = [.. _roots, root];
		}

		if (Volatile.Read(ref _watchingStarted))
			_observeBackgroundTask(root.Supervisor.EnsureWatcherStartedAsync(_disposal.Token), $"{_providerDisplayName} workspace watcher");
	}

	private void RemoveRoot(string normalizedPath)
	{
		RootWatchState root;

		lock (_rootsGate)
		{
			int index = IndexOfRoot(_roots, normalizedPath);

			if (index < 0)
				return;

			root = _roots[index];
			_roots = [.. _roots.Where((_, i) => i != index)];
		}

		root.Supervisor.Dispose();
	}

	private int IndexOfRoot(RootWatchState[] roots, string normalizedPath)
	{
		var target = DocumentUri.FromLocalPath(normalizedPath);

		for (int i = 0; i < roots.Length; i++)
		{
			if (_pathComparer.Equals(DocumentUri.FromLocalPath(roots[i].Supervisor.RootFolderPath), target))
				return i;
		}

		return -1;
	}

	private RootWatchState CreateRootWatch(string rootFolderPath)
	{
		var supervisor = new FileWatchSupervisor(
			new FileWatchSupervisorSpecification(
				rootFolderPath,
				DisplayName: _context.ProviderDisplayName,
				WatchSpecifications: _context.WatchSpecifications,
				FileWatcherFactory: _context.FileWatcherFactory,
				FileSnapshotTrackerFactory: _context.FileSnapshotTrackerFactory
			),

			new FileWatchSupervisorHooks
			{
				IsEnabled = () => _client is not null,
				IsDisposed = () => _disposal.IsDisposed,

				ReportFailure = failure =>
					_context.Owner.RaiseWorkspaceFileWatchFailed(
						FileWatchFailureConversion.ToWorkspaceFileWatchFailure(failure, _context.ProviderDisplayName)
					),

				DispatchAsync = DispatchWorkspaceChangesAsync,
				ObserveBackgroundTask = _context.ObserveBackgroundTask,
			},

			_logger
		);

		return new RootWatchState(supervisor);
	}

	/// <summary>The watch supervisor of one root, with the flag that asks the next replay to rescan it.</summary>
	/// <param name="supervisor">The supervisor that watches the root.</param>
	/// <remarks>
	/// The forwarder sets the flag when it collapsed buffered changes of the root; the next replay rescans each flagged root.
	/// </remarks>
	private sealed class RootWatchState(FileWatchSupervisor supervisor)
	{
		private int _rescanRequested;

		internal FileWatchSupervisor Supervisor { get; } = supervisor;

		internal void RequestRescan() => Volatile.Write(ref _rescanRequested, 1);

		internal bool TakeRescanRequest() => Interlocked.Exchange(ref _rescanRequested, 0) != 0;
	}
}
