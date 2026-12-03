using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Sends one forwarded batch of workspace changes to the language server as LSP notifications.</summary>
/// <remarks>
/// <para>
/// A settings push precedes the watched-files notification when the batch touched a configuration path.
/// The configuration-path hook belongs to the language package, so a fault in it is contained and logged
/// instead of breaking the forwarding; the client contains a fault of its own settings factory the same way.
/// </para>
/// <para>
/// A connection failure marks the connection generation observed before the send unhealthy and propagates,
/// so the forwarder buffers the batch for a later replay.
/// </para>
/// </remarks>
internal sealed class WorkspaceChangeSender
{
	private static readonly WorkspaceFoldersSnapshot s_noFolders = new(Version: 0, [], []);

	private readonly ILanguageServerClient? _client;
	private readonly ProviderLifetime _disposal;
	private readonly Action<long> _markConnectionUnhealthy;

	private readonly Func<string, bool> _isConfigurationPath;

	private readonly string _providerDisplayName;
	private readonly ILogger _logger;

	private readonly Func<WorkspaceFoldersSnapshot> _getWorkspaceFolders;
	private readonly DocumentIdentityPolicy _identityPolicy;

	// The filter built for the watcher list of the last send; the client hands out the same list until a registration changes it.
	private CachedFilter? _cachedFilter;

	/// <param name="owner">The owner callbacks used for client access, disposal probing and connection marking.</param>
	/// <param name="isConfigurationPath">Reports whether a normalized changed path requires a settings refresh.</param>
	/// <param name="providerDisplayName">The provider display name used in hook-containment diagnostics.</param>
	/// <param name="logger">The logger instance.</param>
	/// <param name="getWorkspaceFolders">
	/// Reads the workspace folders as they stand, which a registered string pattern is matched relative to.
	/// </param>
	/// <param name="identityPolicy">
	/// The identity whose case rule decides how a registered pattern matches a path.
	/// </param>
	internal WorkspaceChangeSender(
		WorkspaceChangeOwnerContext owner,
		Func<string, bool> isConfigurationPath,
		string providerDisplayName,
		ILogger logger,
		Func<WorkspaceFoldersSnapshot>? getWorkspaceFolders = null,
		DocumentIdentityPolicy? identityPolicy = null
	)
	{
		_client = owner.Client;
		_disposal = owner.Disposal;
		_markConnectionUnhealthy = owner.MarkConnectionUnhealthy;
		_isConfigurationPath = isConfigurationPath;
		_providerDisplayName = providerDisplayName;
		_logger = logger;
		_getWorkspaceFolders = getWorkspaceFolders ?? (static () => s_noFolders);
		_identityPolicy = identityPolicy ?? new DocumentIdentityPolicy();
	}

	/// <summary>
	/// Sends one forwarded batch: a settings push (when the batch touched a configuration path)
	/// precedes the watched-files notification, and a connection failure marks the generation observed
	/// before the send unhealthy.
	/// </summary>
	/// <param name="changes">The forwarded file changes.</param>
	/// <param name="cancellationToken">A token that can cancel the sends.</param>
	internal async Task SendAsync(IReadOnlyList<FileChange> changes, CancellationToken cancellationToken)
	{
		if (_client is not { } client || _disposal.IsDisposed || changes.Count == 0)
			return;

		long connectionGeneration = client.ConnectionGeneration;

		bool shouldRefreshConfiguration = false;

		var payloads = new List<FileEventPayload>(changes.Count);

		RegisteredFileWatcherFilter? registeredWatchers = GetRegisteredWatcherFilter(client.NegotiatedCapabilities.FileWatchers);
		IReadOnlyList<string> roots = registeredWatchers is null ? [] : _getWorkspaceFolders().RootFolderPaths;

		for (int i = 0; i < changes.Count; i++)
		{
			FileChange change = changes[i];

			// The containment hook is an extension point, so it runs only until the batch has proven to
			// contain a configuration path instead of once per remaining path.
			if (!shouldRefreshConfiguration)
				shouldRefreshConfiguration = RequiresConfigurationRefresh(change.FilePath);

			// A configuration path reaches the server as a settings push whether or not a registered watcher lists it.
			if (registeredWatchers is not null && !registeredWatchers.Accepts(change, roots))
				continue;

			payloads.Add(
				new FileEventPayload(DocumentUri.FromLocalPath(change.FilePath).ToString(), ProtocolFileChangeConversion.ToProtocol(change.Kind))
			);
		}

		if (payloads.Count == 0 && !shouldRefreshConfiguration)
			return;

		try
		{
			if (shouldRefreshConfiguration)
				await client.PushSettingsAsync(cancellationToken).ConfigureAwait(false);

			if (payloads.Count == 0)
				return;

			await client
				.SendNotificationAsync(LspMethodNames.DidChangeWatchedFiles, new DidChangeWatchedFilesParams([.. payloads]), cancellationToken)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			_markConnectionUnhealthy(connectionGeneration);
			throw;
		}
		catch (IOException)
		{
			_markConnectionUnhealthy(connectionGeneration);
			throw;
		}
		catch (ObjectDisposedException) when (!_disposal.IsDisposed)
		{
			_markConnectionUnhealthy(connectionGeneration);
			throw;
		}
	}

	/// <summary>
	/// Returns the filter of the watchers the server registered, or <see langword="null"/> when it registered none.
	/// </summary>
	/// <param name="watchers">The registered watchers of the current connection.</param>
	private RegisteredFileWatcherFilter? GetRegisteredWatcherFilter(IReadOnlyList<FileSystemWatcherPayload> watchers)
	{
		if (watchers.Count == 0)
			return null;

		CachedFilter? cached = Volatile.Read(ref _cachedFilter);

		if (cached is null || !ReferenceEquals(cached.Watchers, watchers))
		{
			cached = new CachedFilter(watchers, new RegisteredFileWatcherFilter(watchers, _identityPolicy));
			Volatile.Write(ref _cachedFilter, cached);
		}

		return cached.Filter;
	}

	private sealed record CachedFilter(IReadOnlyList<FileSystemWatcherPayload> Watchers, RegisteredFileWatcherFilter Filter);

	/// <summary>
	/// Invokes the configuration-path hook, containing failures so a provider defect cannot break file forwarding.
	/// </summary>
	/// <param name="normalizedPath">The normalized path of the changed file.</param>
	/// <returns>
	/// <see langword="true"/> when the path requires a settings refresh; otherwise, <see langword="false"/>.
	/// </returns>
	private bool RequiresConfigurationRefresh(string normalizedPath)
	{
		return CallbackContainment.RunOrDefault(
			callback: () => _isConfigurationPath(normalizedPath),
			fallbackValue: false,

			reportFault: exception =>
				_logger.LogWarning(
					exception,
					"The configuration-path hook failed for the {DisplayName} provider; the failure is contained.",
					_providerDisplayName
				)
		);
	}
}
