using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.WorkspaceSymbols;

/// <summary>
/// Lists the symbols of the whole workspace that match the query, in the mode that the prefix <c>#</c> selects,
/// and opens the one the user picks.
/// </summary>
/// <remarks>
/// The providers filter, as VS Code
/// lets its servers filter, so the mode ranks the rows by the first word of the typed query and hides none. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/QuickPickSymbolsGuide.md#symbols-of-the-workspace">quick pick symbols guide</see>
/// describes the query, the merge of several providers, the contained failures, the rows, and the resolution
/// of a symbol without a range.
/// </remarks>
public sealed class WorkspaceSymbolQuickPickProvider : IQuickPickProvider
{
	private readonly Func<IReadOnlyList<IWorkspaceSymbolProvider>> _getProviders;
	private readonly Func<WorkspaceSymbol, CancellationToken, Task> _openSymbolAsync;
	private readonly DocumentIdentityPolicy _identityPolicy;
	private readonly WorkspaceSymbolQuickPickOptions _options;
	private readonly Action<Exception>? _reportFault;

	/// <param name="getProviders">
	/// Gets the providers to search, in the order their symbols list. It runs on the dispatcher thread.
	/// </param>
	/// <param name="openSymbolAsync">
	/// Opens the document of a symbol at its range, or at its start when the range stayed unknown.
	/// It runs on the dispatcher thread, so it may touch the UI.
	/// </param>
	/// <param name="identityPolicy">
	/// The identity policy of the host, which decides which workspace roots hold a document, and which results name
	/// one document.
	/// </param>
	/// <param name="options">The options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="reportFault">
	/// Receives each failure of a provider that the mode contained, and must not throw.
	/// It runs on the dispatcher thread, so it may touch the UI. A <see langword="null"/> value drops the failures.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="getProviders"/>, <paramref name="openSymbolAsync"/> or <paramref name="identityPolicy"/>
	/// is <see langword="null"/>.
	/// </exception>
	public WorkspaceSymbolQuickPickProvider(
		Func<IReadOnlyList<IWorkspaceSymbolProvider>> getProviders,
		Func<WorkspaceSymbol, CancellationToken, Task> openSymbolAsync,
		DocumentIdentityPolicy identityPolicy,
		WorkspaceSymbolQuickPickOptions? options = null,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(getProviders);
		ArgumentNullException.ThrowIfNull(openSymbolAsync);
		ArgumentNullException.ThrowIfNull(identityPolicy);

		_getProviders = getProviders;
		_openSymbolAsync = openSymbolAsync;
		_identityPolicy = identityPolicy;
		_options = options ?? WorkspaceSymbolQuickPickOptions.Default;
		_reportFault = reportFault;
	}

	/// <inheritdoc/>
	public string Prefix => "#";

	/// <inheritdoc/>
	public string Name => _options.Name;

	/// <inheritdoc/>
	public string Placeholder => _options.Placeholder;

	/// <summary>
	/// Returns <see cref="QuickPickFilterMode.RankOnly"/>, so the controller ranks the symbols that the servers
	/// answered and drops none.
	/// </summary>
	public QuickPickFilterMode FilterMode => QuickPickFilterMode.RankOnly;

	/// <summary>
	/// Returns <see cref="WorkspaceSymbolQuickPickOptions.EmptyText"/>, "No matching workspace symbols" by default.
	/// </summary>
	public string EmptyText => _options.EmptyText;

	/// <summary>
	/// Returns <see cref="WorkspaceSymbolQuickPickOptions.QueryDebounceDelay"/>, 200 ms by default, so the delay of the
	/// controller is not used.
	/// </summary>
	public TimeSpan? QueryDebounceDelay => _options.QueryDebounceDelay;

	/// <inheritdoc/>
	public string GetFilterText(string query)
	{
		ArgumentNullException.ThrowIfNull(query);
		return SymbolQuerySplitter.Split(query).Name;
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<QuickPickItem>> GetItemsAsync(QuickPickRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		(string name, _) = SymbolQuerySplitter.Split(request.Query);

		if (name.Length == 0)
			return [];

		IReadOnlyList<IWorkspaceSymbolProvider> providers = _getProviders();
		var merger = new WorkspaceSymbolMerger(providers, _identityPolicy);

		var matcher = new SymbolQueryMatcher(request.Query);

		// The symbols that streaming providers report list while the answer is pending. The merged answer replaces them, and the quick pick
		// ignores a listing that arrives after it.
		using InterimForwarder? progress = request.ReportInterimItems is { } report
			? new InterimForwarder(_options.InterimInterval, entries => report(CreateItems(entries, matcher)))
			: null;

		// The wait resumes on the dispatcher thread, so the failures below reach the host there, one after another and in the order of the providers.
		WorkspaceSymbolMergeResult merged = await MergeAsync(merger, name, progress, cancellationToken).ConfigureAwait(true);

		IReadOnlyList<Exception> faults = merged.Faults;

		// A server that loads its projects answers an empty list, so a search that found nothing waits for the load and asks again instead of
		// showing that no symbol matches. The query stays pending meanwhile, which the quick pick shows as its busy state.
		if (merged.Entries.Count == 0 && await WaitForLoadingAsync(providers, cancellationToken).ConfigureAwait(true))
		{
			WorkspaceSymbolMergeResult second = await MergeAsync(merger, name, progress, cancellationToken).ConfigureAwait(true);

			// The failures of the first pass still count, because the second answer replaces the entries and not what went wrong before.
			faults = [.. faults, .. second.Faults];
			merged = second;
		}

		foreach (Exception fault in faults)
			_reportFault?.Invoke(fault);

		return CreateItems(merged.Entries, matcher);
	}

	/// <inheritdoc/>
	public async Task AcceptAsync(QuickPickAcceptRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (request.Item.Tag is not WorkspaceSymbolEntry entry)
			return;

		WorkspaceSymbol symbol = entry.Symbol;

		if (symbol.Location.Range is null && entry.Provider is IWorkspaceSymbolResolver resolver)
		{
			try
			{
				// The open below touches the UI, so the wait resumes on the dispatcher thread whatever thread the resolver finishes on.
				symbol = await resolver.ResolveAsync(symbol, cancellationToken).ConfigureAwait(true);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception exception)
			{
				_reportFault?.Invoke(exception);
			}
		}

		await _openSymbolAsync(symbol, cancellationToken).ConfigureAwait(true);
	}

	// Waits until every provider that is loading has finished, and tells whether it waited for one; the wait is bounded by the option.
	private async Task<bool> WaitForLoadingAsync(IReadOnlyList<IWorkspaceSymbolProvider> providers, CancellationToken cancellationToken)
	{
		if (_options.LoadTimeout == TimeSpan.Zero)
			return false;

		var waits = new List<Task>();

		foreach (IWorkspaceSymbolProvider provider in providers)
		{
			if (provider is IWorkspaceSymbolReadiness { IsLoading: true } readiness)
				waits.Add(readiness.WaitUntilLoadedAsync(cancellationToken));
		}

		if (waits.Count == 0)
			return false;

		try
		{
			await Task.WhenAll(waits).WaitAsync(_options.LoadTimeout, cancellationToken).ConfigureAwait(true);
		}
		catch (TimeoutException)
		{
			// A load that outlasts the bound is answered with what the search found, so the mode never waits for a server that never says it is done.
			return false;
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// A provider whose wait fails costs its own wait and no other.
			_reportFault?.Invoke(exception);
		}

		return true;
	}

	private static Task<WorkspaceSymbolMergeResult> MergeAsync(
		WorkspaceSymbolMerger merger,
		string name,
		IProgress<IReadOnlyList<WorkspaceSymbolEntry>>? progress,
		CancellationToken cancellationToken
	)
	{
		var request = new WorkspaceSymbolRequest(name);
		return progress is null ? merger.MergeAsync(request, cancellationToken) : merger.MergeStreamingAsync(request, progress, cancellationToken);
	}

	// Lists the newest entries once for each interval, on a pool thread, where Progress<T> would post to the synchronization context of the creating
	// thread. A report with an interval of zero lists at once, on the thread of the provider.
	private sealed class InterimForwarder(TimeSpan interval, Action<IReadOnlyList<WorkspaceSymbolEntry>> list)
		: IProgress<IReadOnlyList<WorkspaceSymbolEntry>>,
			IDisposable
	{
		private readonly object _sync = new();

		private IReadOnlyList<WorkspaceSymbolEntry>? _latest;
		private Timer? _timer;
		private bool _isDisposed;

		public void Report(IReadOnlyList<WorkspaceSymbolEntry> value)
		{
			lock (_sync)
			{
				if (_isDisposed)
					return;

				if (interval != TimeSpan.Zero)
				{
					_latest = value;
					_timer ??= new Timer(callback: _ => Flush(), state: null, dueTime: interval, period: Timeout.InfiniteTimeSpan);

					return;
				}
			}

			Forward(value);
		}

		public void Dispose()
		{
			lock (_sync)
			{
				_isDisposed = true;
				_latest = null;

				_timer?.Dispose();
				_timer = null;
			}
		}

		private void Flush()
		{
			IReadOnlyList<WorkspaceSymbolEntry>? entries;

			lock (_sync)
			{
				entries = _latest;
				_latest = null;
				_timer?.Dispose();
				_timer = null;
			}

			if (entries is not null)
				Forward(entries);
		}

		private void Forward(IReadOnlyList<WorkspaceSymbolEntry> entries)
		{
			try
			{
				list(entries);
			}
			catch (Exception)
			{
				// The answer lists the same entries and reports the failure on the dispatcher thread, which this is not, and a failure must not
				// reach the progress callback of the provider.
			}
		}
	}

	private List<QuickPickItem> CreateItems(IReadOnlyList<WorkspaceSymbolEntry> entries, SymbolQueryMatcher matcher)
	{
		var items = new List<QuickPickItem>();

		foreach (WorkspaceSymbolEntry entry in entries)
		{
			WorkspaceSymbol symbol = entry.Symbol;
			string description = Describe(symbol);

			if (!matcher.MatchesContainerWords(symbol.Name, description))
				continue;

			// The key of an entry is unique within its document in the merged list, so no two rows share an item key.
			items.Add(
				new QuickPickItem($"{symbol.Location.DocumentUri}|{entry.Key}", symbol.Name)
				{
					Description = description,
					IconKey = symbol.Kind.ToIconKey(),
					IsDeprecated = symbol.IsDeprecated,
					Tag = entry,
				}
			);
		}

		return items;
	}

	private string Describe(WorkspaceSymbol symbol)
	{
		string path = DescribePath(symbol.Location.DocumentUri);
		return symbol.ContainerName is { } container ? $"{container}{_options.ContainerSeparator}{path}" : path;
	}

	// The path of the document below its root, written with slashes, or the URI as the provider spelled it when the document is no file.
	private string DescribePath(DocumentUri documentUri)
	{
		if (documentUri.LocalPath is not { } normalized)
			return documentUri.ToString();

		string fileName = Path.GetFileName(normalized);
		string? folder = Path.GetDirectoryName(normalized);

		if (string.IsNullOrEmpty(folder))
			return fileName;

		string? described = LocalPath.DescribeFolder(_options.RootFolderPaths, folder, _identityPolicy.Comparer);

		return string.IsNullOrEmpty(described) ? fileName : $"{described}/{fileName}";
	}
}
