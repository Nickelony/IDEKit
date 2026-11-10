using System.Globalization;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;

/// <summary>Asks several workspace symbol providers at once and answers with their symbols merged into one list.</summary>
/// <remarks>
/// <para>
/// The merger asks every provider in parallel with the one token it receives, so canceling the token cancels them all, and lists the symbols
/// of the first provider first, each in the order its provider gave them. A symbol that two providers list alike (the same document, kind, container,
/// name and start of the range) is listed once under the first provider that gave it.
/// </para>
/// <para>
/// A provider that throws costs its own symbols and no others. Its failure reaches the <c>reportFault</c>
/// callback when a caller asks through <see cref="GetWorkspaceSymbolsAsync"/>, and <see cref="WorkspaceSymbolMergeResult.Faults"/> lists
/// it when a caller asks through <see cref="MergeAsync"/>. A cancellation of the supplied token ends the whole request, but a provider that cancels
/// on its own, as a timeout does, counts as a failure.
/// </para>
/// </remarks>
public sealed class WorkspaceSymbolMerger : IWorkspaceSymbolProvider
{
	private readonly IWorkspaceSymbolProvider[] _providers;
	private readonly IEqualityComparer<DocumentUri> _documentComparer;
	private readonly Action<Exception>? _reportFault;

	/// <param name="providers">The providers to ask, in the order their symbols list. The merger copies the list.</param>
	/// <param name="documentComparer">
	/// Compares the documents of two symbols for the duplicate rule, or <see langword="null"/> to use the comparer
	/// of the default <see cref="DocumentIdentityPolicy"/>. A host passes the comparer of its own policy.
	/// </param>
	/// <param name="reportFault">
	/// Receives each failure of a provider after <see cref="GetWorkspaceSymbolsAsync"/> has heard from all of them, in the order
	/// of the providers, on the thread that finished the wait, and must not throw. A <see langword="null"/> value drops the failures.
	/// <see cref="MergeAsync"/> never calls it.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="providers"/> or one of its elements is <see langword="null"/>.</exception>
	public WorkspaceSymbolMerger(
		IReadOnlyList<IWorkspaceSymbolProvider> providers,
		IEqualityComparer<DocumentUri>? documentComparer = null,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(providers);

		_providers = [.. providers];

		foreach (IWorkspaceSymbolProvider provider in _providers)
			ArgumentNullException.ThrowIfNull(provider, nameof(providers));

		_documentComparer = documentComparer ?? new DocumentIdentityPolicy().Comparer;
		_reportFault = reportFault;
	}

	/// <summary>Asks every provider and merges the answers, with the provider of each symbol and the failures kept apart.</summary>
	/// <param name="request">The query to ask every provider.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The merged entries and the failures, so a host can resolve a symbol with the provider that listed it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public async Task<WorkspaceSymbolMergeResult> MergeAsync(WorkspaceSymbolRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		var asks = new Task<Answer>[_providers.Length];

		for (int index = 0; index < asks.Length; index++)
			asks[index] = AskAsync(_providers[index], request, cancellationToken);

		Answer[] answers = await Task.WhenAll(asks).ConfigureAwait(false);

		var entries = new List<WorkspaceSymbolEntry>();
		var faults = new List<Exception>();
		var seen = new Dictionary<DocumentUri, HashSet<string>>(_documentComparer);

		for (int index = 0; index < answers.Length; index++)
		{
			if (answers[index].Fault is { } fault)
				faults.Add(fault);

			foreach (WorkspaceSymbol symbol in answers[index].Symbols)
			{
				string identity = IdentityOf(symbol);

				if (!seen.TryGetValue(symbol.Location.DocumentUri, out HashSet<string>? identities))
					seen[symbol.Location.DocumentUri] = identities = new HashSet<string>(StringComparer.Ordinal);

				if (identities.Add(identity))
					entries.Add(new WorkspaceSymbolEntry(_providers[index], symbol, identity));
			}
		}

		return new WorkspaceSymbolMergeResult(entries, faults);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The failures of the providers reach the callback of the constructor, and the answer holds the symbols of the providers that did not fail.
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

	private static async Task<Answer> AskAsync(IWorkspaceSymbolProvider provider, WorkspaceSymbolRequest request, CancellationToken cancellationToken)
	{
		try
		{
			return new Answer(await provider.GetWorkspaceSymbolsAsync(request, cancellationToken).ConfigureAwait(false) ?? [], null);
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

	private static string IdentityOf(WorkspaceSymbol symbol)
	{
		string start = symbol.Location.Range is { } range ? $"{range.Start.Line}:{range.Start.Character}" : "?";
		return string.Create(CultureInfo.InvariantCulture, $"{(int)symbol.Kind}|{symbol.ContainerName}|{symbol.Name}|{start}");
	}

	// What one provider answered: its symbols, or the failure that cost them.
	private readonly record struct Answer(IReadOnlyList<WorkspaceSymbol> Symbols, Exception? Fault);
}
