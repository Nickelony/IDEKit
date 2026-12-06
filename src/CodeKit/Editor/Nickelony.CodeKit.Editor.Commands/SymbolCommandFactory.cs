using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>
/// Creates the queries that list the symbols of a document and search the symbols of the workspace from the providers
/// of the host.
/// </summary>
internal sealed class SymbolCommandFactory(EditorPathResolver paths, EditorCommandHooks hooks, EditorCommandOptions options)
{
	private const string GetDocumentSymbols = "editor.getDocumentSymbols";
	private const string SearchWorkspaceSymbols = "editor.searchWorkspaceSymbols";

	internal IEnumerable<CommandDescriptor> Create()
	{
		if (hooks.GetDocumentSymbolProvider is { } providerFor && hooks.ReadTextAsync is { } readTextAsync)
		{
			yield return CommandDescriptor
				.Create<GetDocumentSymbolsArguments, DocumentSymbolsReading>(
					GetDocumentSymbols,
					CommandKind.Query,
					(arguments, _, cancellationToken) => ListDocumentSymbolsAsync(providerFor, readTextAsync, arguments, cancellationToken)
				)
				.WithTitle("List document symbols")
				.WithCategory("Editor")
				.WithDescription(
					"Lists the symbols a document declares, such as its types, functions and fields, as a tree in document order with the range of each. "
						+ "Call it to learn the shape of a file before you read it, then read or select a range. An open document always works, and a file that is not open works only when the application has a provider for its language. The answer is "
						+ "read-only. Lines and characters are zero-based, characters count UTF-16 code units, and the end of a range is exclusive."
				);
		}

		if (hooks.GetWorkspaceSymbolProviders is { } providers)
		{
			yield return CommandDescriptor
				.Create<SearchWorkspaceSymbolsArguments, WorkspaceSymbolsReading>(
					SearchWorkspaceSymbols,
					CommandKind.Query,
					(arguments, _, cancellationToken) => SearchAsync(providers, arguments, cancellationToken)
				)
				.WithTitle("Search workspace symbols")
				.WithCategory("Editor")
				.WithDescription(
					"Searches the symbols that the language servers know across the workspace by name, and answers where each is declared. Call it to find a "
						+ "type or a function without knowing its file. A server that is still loading its projects answers nothing at first, so read again after "
						+ "a moment if a name you know is missing. The answer is read-only. Lines and characters are zero-based, characters count UTF-16 code "
						+ "units, and the end of a range is exclusive."
				);
		}
	}

	private async Task<DocumentSymbolsReading> ListDocumentSymbolsAsync(
		Func<DocumentUri, IDocumentSymbolProvider?> providerFor,
		Func<DocumentUri, CancellationToken, Task<string?>> readTextAsync,
		GetDocumentSymbolsArguments arguments,
		CancellationToken cancellationToken
	)
	{
		CommandArgumentValidation.ValidateNonNegative(arguments.MaxCount, "maxCount");

		DocumentUri uri = paths.ResolveUri(arguments.Path);
		string path = EditorPathResolver.PathOf(uri);

		IDocumentSymbolProvider provider = providerFor(uri) ?? throw new CommandUnavailableException($"No provider lists the symbols of {path}.");
		string text = await readTextAsync(uri, cancellationToken).ConfigureAwait(true) ?? throw new CommandUnavailableException($"{path} cannot be read.");

		// A provider with no answer lists no symbol, and the filter narrows the outline that the provider answered.
		IReadOnlyList<DocumentSymbol> symbols = DocumentSymbolFilter.FilterByName(
			await provider.GetDocumentSymbolsAsync(new DocumentSymbolRequest(uri, text), cancellationToken).ConfigureAwait(true) ?? [],
			arguments.Filter ?? string.Empty
		);

		var lines = TextLineMap.Build(text);

		int budget = arguments.MaxCount;
		int total = CountSymbols(symbols);

		return new DocumentSymbolsReading(path, total, Truncated: total > arguments.MaxCount, Symbols: ToReadings(symbols, lines, ref budget));
	}

	private async Task<WorkspaceSymbolsReading> SearchAsync(
		Func<IReadOnlyList<IWorkspaceSymbolProvider>> providersOf,
		SearchWorkspaceSymbolsArguments arguments,
		CancellationToken cancellationToken
	)
	{
		if (string.IsNullOrWhiteSpace(arguments.Query))
			throw new CommandInvalidArgumentsException("Pass the text to search symbol names for.");

		CommandArgumentValidation.ValidateNonNegative(arguments.MaxCount, "maxCount");

		IReadOnlyList<IWorkspaceSymbolProvider> providers = providersOf();

		if (providers.Count == 0)
			throw new CommandUnavailableException("No language server answers workspace symbols now. Start the one for the language first.");

		var merger = new WorkspaceSymbolMerger(providers, paths.IdentityPolicy);
		var request = new WorkspaceSymbolRequest(arguments.Query);

		WorkspaceSymbolMergeResult merged = await merger.MergeAsync(request, cancellationToken).ConfigureAwait(true);

		// A server that loads its projects answers an empty list, so a search that found nothing waits for the load and asks again.
		if (merged.Entries.Count == 0 && await WaitForLoadingAsync(providers, cancellationToken).ConfigureAwait(true))
			merged = await merger.MergeAsync(request, cancellationToken).ConfigureAwait(true);

		List<WorkspaceSymbolEntry> inside = paths.WhereReachable(merged.Entries, entry => entry.Symbol.Location.DocumentUri);

		if (inside.Count == 0 && merged.Faults.Count > 0)
			throw new CommandUnavailableException($"The language server failed to search: {merged.Faults[0].Message}", merged.Faults[0]);

		List<WorkspaceSymbolReading> readings = [];

		foreach (WorkspaceSymbolEntry entry in inside.Take(arguments.MaxCount))
			readings.Add(ToReading(await ResolveAsync(entry, cancellationToken).ConfigureAwait(true)));

		return new WorkspaceSymbolsReading(
			Query: arguments.Query,
			Total: inside.Count,
			Truncated: inside.Count > arguments.MaxCount,
			Symbols: readings
		);
	}

	// Waits until every provider that is loading has finished and tells whether it waited, bounded by the option, so the search never waits for a
	// server that never says it is done.
	private async Task<bool> WaitForLoadingAsync(IReadOnlyList<IWorkspaceSymbolProvider> providers, CancellationToken cancellationToken)
	{
		if (options.WorkspaceSymbolLoadTimeout == TimeSpan.Zero)
			return false;

		Task[] waits =
		[
			.. providers
				.OfType<IWorkspaceSymbolReadiness>()
				.Where(readiness => readiness.IsLoading)
				.Select(readiness => readiness.WaitUntilLoadedAsync(cancellationToken)),
		];

		if (waits.Length == 0)
			return false;

		try
		{
			await Task.WhenAll(waits).WaitAsync(options.WorkspaceSymbolLoadTimeout, cancellationToken).ConfigureAwait(true);
		}
		catch (TimeoutException)
		{
			// A load that outlasts the bound is answered with what the search found.
			return false;
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// A provider whose wait fails costs its own wait, and the search asks again with the symbols the others hold.
		}

		return true;
	}

	// A provider lists symbols cheaply and may leave the range to the resolution of the one symbol, which an agent that reads the range needs.
	private static async Task<WorkspaceSymbol> ResolveAsync(WorkspaceSymbolEntry entry, CancellationToken cancellationToken)
	{
		if (entry.Symbol.Location.Range is not null || entry.Provider is not IWorkspaceSymbolResolver resolver)
			return entry.Symbol;

		try
		{
			return await resolver.ResolveAsync(entry.Symbol, cancellationToken).ConfigureAwait(true);
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
		{
			// A symbol that cannot be resolved stays in the answer without a range, which the answer allows.
			return entry.Symbol;
		}
	}

	private static WorkspaceSymbolReading ToReading(WorkspaceSymbol symbol)
	{
		return new WorkspaceSymbolReading(
			Name: symbol.Name,
			Kind: symbol.Kind,
			ContainerName: symbol.ContainerName,
			Path: EditorPathResolver.PathOf(symbol.Location.DocumentUri),
			Range: symbol.Location.Range,
			IsDeprecated: symbol.IsDeprecated
		);
	}

	private static int CountSymbols(IReadOnlyList<DocumentSymbol> symbols)
	{
		int count = symbols.Count;

		foreach (DocumentSymbol symbol in symbols)
			count += CountSymbols(symbol.Children);

		return count;
	}

	// The budget counts a symbol before its children, so a cut keeps the outline from the top down.
	private static List<SymbolReading> ToReadings(IReadOnlyList<DocumentSymbol> symbols, TextLineMap lines, ref int budget)
	{
		List<SymbolReading> readings = [];

		foreach (DocumentSymbol symbol in symbols)
		{
			if (budget <= 0)
				break;

			budget--;

			readings.Add(
				new SymbolReading(
					Name: symbol.Name,
					Kind: symbol.Kind,
					Detail: symbol.Detail,
					Range: PositionsOf(symbol.Range, lines),
					SelectionRange: PositionsOf(symbol.SelectionRange, lines),
					Children: ToReadings(symbol.Children, lines, ref budget)
				)
			);
		}

		return readings;
	}

	// A provider may report a range past the end of the text, which the answer clamps instead of failing on.
	private static TextPositionRange? PositionsOf(TextRange? range, TextLineMap lines)
	{
		if (range is not { } found)
			return null;

		int start = Math.Clamp(found.Offset, 0, lines.TextLength);
		int end = Math.Clamp(found.EndOffset, start, lines.TextLength);

		return lines.GetPositionRange(TextRange.FromBounds(start, end));
	}
}
