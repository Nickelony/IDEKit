using System.Globalization;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;

/// <summary>
/// Asks several workspace symbol providers at once and answers with their symbols merged into one list.
/// </summary>
/// <remarks>
/// <para>
/// The merger asks every provider in parallel with the one token it receives,
/// so canceling the token cancels them all, and lists the symbols of the first provider first, each in the order
/// its provider gave them. A symbol that two providers list alike (the same document, kind, container, name and start
/// of the range) is listed once under the first provider that gave it. The rule holds across providers only: a
/// provider's own list passes through whole, so two symbols that it lists alike, as a provider does for symbols without
/// a range, stay two, and the later one takes an occurrence suffix in its <see cref="WorkspaceSymbolEntry.Key"/>.
/// </para>
/// <para>
/// A provider that throws costs its own symbols and no others. Its failure reaches
/// the <c>reportFault</c> callback when a caller asks through <see cref="GetWorkspaceSymbolsAsync"/>,
/// and <see cref="WorkspaceSymbolMergeResult.Faults"/> lists it when a caller
/// asks through <see cref="MergeAsync(WorkspaceSymbolRequest, CancellationToken)"/>. A cancellation of the supplied
/// token ends the whole request, but a provider that cancels on its own, as a timeout does, counts as a failure.
/// </para>
/// <para>
/// Used as an <see cref="IWorkspaceSymbolProvider"/>, the merger neither streams nor reports readiness: only
/// <see cref="MergeStreamingAsync"/> reports the batches of an <see cref="IWorkspaceSymbolStreamingProvider"/>, and the
/// merger does not implement <see cref="IWorkspaceSymbolReadiness"/>. A host that waits for loading therefore asks its
/// own providers, as the workspace symbol quick pick and the symbol commands of the editor do.
/// </para>
/// </remarks>
public sealed class WorkspaceSymbolMerger : IWorkspaceSymbolProvider
{
	private readonly IWorkspaceSymbolProvider[] _providers;
	private readonly DocumentUriComparer _documentComparer;
	private readonly Action<Exception>? _reportFault;

	/// <param name="providers">
	/// The providers to ask, in the order their symbols list. The merger copies the list.
	/// </param>
	/// <param name="identityPolicy">
	/// The identity policy of the host, which decides whether the documents of two symbols are one document
	/// for the duplicate rule.
	/// </param>
	/// <param name="reportFault">
	/// Receives each failure of a provider
	/// after <see cref="GetWorkspaceSymbolsAsync"/> has heard from all of them, in the order of the providers,
	/// on the thread that finished the wait, and must not throw. A <see langword="null"/> value drops the failures.
	/// <see cref="MergeAsync(WorkspaceSymbolRequest, CancellationToken)"/> never calls it.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="providers"/>, one of its elements or <paramref name="identityPolicy"/> is
	/// <see langword="null"/>.
	/// </exception>
	public WorkspaceSymbolMerger(
		IReadOnlyList<IWorkspaceSymbolProvider> providers,
		DocumentIdentityPolicy identityPolicy,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(providers);
		ArgumentNullException.ThrowIfNull(identityPolicy);

		_providers = [.. providers];

		foreach (IWorkspaceSymbolProvider provider in _providers)
			ArgumentNullException.ThrowIfNull(provider, nameof(providers));

		_documentComparer = identityPolicy.Comparer;
		_reportFault = reportFault;
	}

	/// <summary>
	/// Asks every provider and merges the answers, with the provider of each symbol and the failures kept apart.
	/// </summary>
	/// <param name="request">The query to ask every provider.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The merged entries and the failures, so a host can resolve a symbol with the provider that listed it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public Task<WorkspaceSymbolMergeResult> MergeAsync(WorkspaceSymbolRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return MergeCoreAsync(request, progress: null, cancellationToken);
	}

	/// <summary>
	/// Asks every provider
	/// like <see cref="MergeAsync(WorkspaceSymbolRequest, CancellationToken)"/> does, and reports the symbols
	/// that the providers stream before the answer is complete.
	/// </summary>
	/// <param name="request">The query to ask every provider.</param>
	/// <param name="progress">
	/// Receives the entries that have arrived so far each time a batch of a provider that implements
	/// <see cref="IWorkspaceSymbolStreamingProvider"/> adds an entry; an empty batch, or one whose symbols
	/// another provider listed first, reports nothing. The entries are in arrival order and hold no duplicate,
	/// and each report holds the entries of the earlier ones, so a host replaces what it listed. Reports are serialized
	/// and run on the thread of the provider.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The merged entries and the failures, which hold every symbol, whether or not a provider streamed it.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> or <paramref name="progress"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public Task<WorkspaceSymbolMergeResult> MergeStreamingAsync(
		WorkspaceSymbolRequest request,
		IProgress<IReadOnlyList<WorkspaceSymbolEntry>> progress,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(progress);

		return MergeCoreAsync(request, progress, cancellationToken);
	}

	private async Task<WorkspaceSymbolMergeResult> MergeCoreAsync(
		WorkspaceSymbolRequest request,
		IProgress<IReadOnlyList<WorkspaceSymbolEntry>>? progress,
		CancellationToken cancellationToken
	)
	{
		StreamedEntrySet? streamed = progress is null ? null : new StreamedEntrySet(progress, _documentComparer);
		var asks = new Task<Answer>[_providers.Length];

		for (int index = 0; index < asks.Length; index++)
			asks[index] = AskAsync(provider: _providers[index], request, streamed, cancellationToken);

		Answer[] answers = await Task.WhenAll(asks).ConfigureAwait(false);

		// A provider that answers nothing on cancellation returns normally, so the canceled query is reported here and not as a merged result.
		cancellationToken.ThrowIfCancellationRequested();

		var entries = new List<WorkspaceSymbolEntry>();
		var faults = new List<Exception>();

		// The keys that the earlier providers listed, per document, which the later providers may not list again.
		var listedEarlier = new Dictionary<DocumentUri, HashSet<string>>(_documentComparer);

		for (int index = 0; index < answers.Length; index++)
		{
			if (answers[index].Fault is { } fault)
				faults.Add(fault);

			var counts = new KeyCounts(_documentComparer);

			foreach (WorkspaceSymbol symbol in answers[index].Symbols)
			{
				string key = KeyOf(symbol);

				if (listedEarlier.TryGetValue(symbol.Location.DocumentUri, out HashSet<string>? keys) && keys.Contains(key))
					continue;

				entries.Add(new WorkspaceSymbolEntry(_providers[index], symbol, counts.Next(symbol.Location.DocumentUri, key)));
			}

			foreach ((DocumentUri documentUri, string key) in counts.Listed)
			{
				if (!listedEarlier.TryGetValue(documentUri, out HashSet<string>? keys))
					listedEarlier[documentUri] = keys = new HashSet<string>(StringComparer.Ordinal);

				keys.Add(key);
			}
		}

		return new WorkspaceSymbolMergeResult(entries, faults);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The failures of the providers reach the callback of the constructor, and the answer holds the symbols
	/// of the providers that did not fail.
	/// </remarks>
	public async Task<IReadOnlyList<WorkspaceSymbol>> GetWorkspaceSymbolsAsync(
		WorkspaceSymbolRequest request,
		CancellationToken cancellationToken = default
	)
	{
		WorkspaceSymbolMergeResult merged = await MergeAsync(request, cancellationToken).ConfigureAwait(false);

		if (_reportFault is { } reportFault)
		{
			foreach (Exception fault in merged.Faults)
				reportFault(fault);
		}

		return [.. merged.Entries.Select(entry => entry.Symbol)];
	}

	private static async Task<Answer> AskAsync(
		IWorkspaceSymbolProvider provider,
		WorkspaceSymbolRequest request,
		StreamedEntrySet? streamed,
		CancellationToken cancellationToken
	)
	{
		try
		{
			Task<IReadOnlyList<WorkspaceSymbol>> ask =
				streamed is not null && provider is IWorkspaceSymbolStreamingProvider streaming
					? streaming.StreamWorkspaceSymbolsAsync(request, new BatchForwarder(batch => streamed.Add(provider, batch)), cancellationToken)
					: provider.GetWorkspaceSymbolsAsync(request, cancellationToken);

			return new Answer(await ask.ConfigureAwait(false) ?? [], null);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			return new Answer([], exception);
		}
	}

	private static string KeyOf(WorkspaceSymbol symbol)
	{
		string start = symbol.Location.Range is { } range ? $"{range.Start.Line}:{range.Start.Character}" : "?";
		return string.Create(CultureInfo.InvariantCulture, $"{symbol.Kind.Identifier}|{symbol.ContainerName}|{symbol.Name}|{start}");
	}

	// Counts the symbols that one provider lists under one key, and gives the later ones of a key the occurrence suffix. A key ends in a start,
	// which is a line and a character or a question mark, so a suffix never collides with the key of another symbol.
	private sealed class KeyCounts(IEqualityComparer<DocumentUri> documentComparer)
	{
		private readonly Dictionary<DocumentUri, Dictionary<string, int>> _counts = new(documentComparer);

		internal IEnumerable<(DocumentUri DocumentUri, string Key)> Listed =>
			_counts.SelectMany(document => document.Value.Keys.Select(key => (document.Key, key)));

		internal string Next(DocumentUri documentUri, string key)
		{
			if (!_counts.TryGetValue(documentUri, out Dictionary<string, int>? keys))
				_counts[documentUri] = keys = new Dictionary<string, int>(StringComparer.Ordinal);

			int occurrence = keys.GetValueOrDefault(key) + 1;
			keys[key] = occurrence;

			return occurrence == 1 ? key : string.Create(CultureInfo.InvariantCulture, $"{key}|#{occurrence}");
		}
	}

	// What one provider answered: its symbols, or the failure that cost them.
	private readonly record struct Answer(IReadOnlyList<WorkspaceSymbol> Symbols, Exception? Fault);

	// Reports a batch on the thread of the provider, where Progress<T> would post it to the synchronization context of the creating thread.
	private sealed class BatchForwarder(Action<IReadOnlyList<WorkspaceSymbol>> receive) : IProgress<IReadOnlyList<WorkspaceSymbol>>
	{
		public void Report(IReadOnlyList<WorkspaceSymbol> value) => receive(value);
	}

	// The entries that streamed in so far, which each batch extends and reports whole. A symbol that another provider listed first is left
	// out, and the symbols of one provider all stay, as the final merge keeps them.
	private sealed class StreamedEntrySet(IProgress<IReadOnlyList<WorkspaceSymbolEntry>> progress, IEqualityComparer<DocumentUri> documentComparer)
	{
		private readonly object _sync = new();
		private readonly List<WorkspaceSymbolEntry> _entries = [];
		private readonly Dictionary<DocumentUri, Dictionary<string, IWorkspaceSymbolProvider>> _owners = new(documentComparer);
		private readonly Dictionary<IWorkspaceSymbolProvider, KeyCounts> _counts = [];

		internal void Add(IWorkspaceSymbolProvider provider, IReadOnlyList<WorkspaceSymbol> batch)
		{
			lock (_sync)
			{
				int before = _entries.Count;

				if (!_counts.TryGetValue(provider, out KeyCounts? counts))
					_counts[provider] = counts = new KeyCounts(documentComparer);

				foreach (WorkspaceSymbol symbol in batch)
				{
					string key = KeyOf(symbol);

					if (!_owners.TryGetValue(symbol.Location.DocumentUri, out Dictionary<string, IWorkspaceSymbolProvider>? owners))
						_owners[symbol.Location.DocumentUri] = owners = new Dictionary<string, IWorkspaceSymbolProvider>(StringComparer.Ordinal);

					if (!owners.TryAdd(key, provider) && !ReferenceEquals(owners[key], provider))
						continue;

					_entries.Add(new WorkspaceSymbolEntry(provider, symbol, counts.Next(symbol.Location.DocumentUri, key)));
				}

				// The report runs under the lock, so two providers cannot deliver their snapshots out of order.
				if (_entries.Count > before)
					progress.Report([.. _entries]);
			}
		}
	}
}
