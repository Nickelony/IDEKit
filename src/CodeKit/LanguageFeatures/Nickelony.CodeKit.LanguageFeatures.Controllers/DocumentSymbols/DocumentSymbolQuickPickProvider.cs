using System.Globalization;
using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.FuzzyMatching;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;

/// <summary>
/// Lists the symbols of the active document in the mode that the prefix <c>@</c> selects, or <c>@:</c> when it groups
/// by kind.
/// </summary>
/// <remarks>
/// The mode filters and ranks the rows itself, as VS Code does: the first word of the query must match the name,
/// the words after it must match the container, and a query that matches the name as a whole needs no container. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/QuickPickSymbolsGuide.md#symbols-of-the-file">quick pick symbols guide</see>
/// describes the rows, the grouped mode, the preview, and the outline request that a stay in the mode shares.
/// </remarks>
public sealed class DocumentSymbolQuickPickProvider : IQuickPickProvider
{
	private readonly Func<SymbolDocumentDescriptor?> _getDocument;
	private readonly DocumentSymbolQuickPickOptions _options;
	private readonly Action<Exception>? _reportFault;
	private readonly QuickPickGroup _symbolsGroup;
	private readonly object _outlineGate = new();

	private (SymbolDocumentDescriptor Document, Task<IReadOnlyList<OutlineEntry>> Outline, CancellationTokenSource Cancellation)? _outline;
	private CodeEditor? _previewed;
	private Exception? _lastReportedFault;

	/// <param name="getDocument">
	/// Gets the document to list the symbols of, or <see langword="null"/> when no document has an outline.
	/// It runs on the dispatcher thread.
	/// </param>
	/// <param name="options">The options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="reportFault">
	/// Receives the failure of the outline request, once. It runs on the dispatcher thread, so it may touch the UI.
	/// A <see langword="null"/> value drops the failure.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="getDocument"/> is <see langword="null"/>.</exception>
	public DocumentSymbolQuickPickProvider(
		Func<SymbolDocumentDescriptor?> getDocument,
		DocumentSymbolQuickPickOptions? options = null,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(getDocument);

		_getDocument = getDocument;
		_options = options ?? DocumentSymbolQuickPickOptions.Default;
		_reportFault = reportFault;
		_symbolsGroup = new QuickPickGroup("symbols", _options.SymbolsLabel) { ShowCount = true };
	}

	/// <inheritdoc/>
	public string Prefix => _options.GroupByKind ? "@:" : "@";

	/// <inheritdoc/>
	public string Name => _options.GroupByKind ? _options.GroupedName : _options.Name;

	/// <inheritdoc/>
	public string Placeholder => _options.Placeholder;

	/// <summary>
	/// Returns <see cref="QuickPickFilterMode.None"/>, so the controller keeps the order of the symbols that the provider
	/// filtered itself.
	/// </summary>
	public QuickPickFilterMode FilterMode => QuickPickFilterMode.None;

	/// <summary>
	/// Returns <see cref="DocumentSymbolQuickPickOptions.EmptyText"/>, "No matching editor symbols" by default.
	/// </summary>
	public string EmptyText => _options.EmptyText;

	/// <inheritdoc/>
	public async Task<IReadOnlyList<QuickPickItem>> GetItemsAsync(QuickPickRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (_getDocument() is not { } document)
			return [Hint(_options.NoDocumentText)];

		Task<IReadOnlyList<OutlineEntry>> outline = ShareOutline(document);
		IReadOnlyList<OutlineEntry> entries;

		try
		{
			// The wait resumes on the dispatcher thread, so the fault below reaches the host there.
			entries = await outline.WaitAsync(cancellationToken).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			// A superseded query ends here. The end of the stay cancels the request, and that answer is dropped without a fault.
			cancellationToken.ThrowIfCancellationRequested();

			if (!outline.IsCanceled && !ReferenceEquals(Interlocked.Exchange(ref _lastReportedFault, exception), exception))
				_reportFault?.Invoke(exception);

			entries = [];
		}

		InitialActiveKey = FindSymbolAtCaret(document.Target, entries);

		return entries.Count == 0 ? [Hint(_options.NoSymbolsText)] : Rank(document, entries, request.Query);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The key names the innermost symbol whose extent holds the caret of the document, so the mode starts
	/// on the symbol the caret is in, as the symbol mode of VS Code does. A caret outside every symbol names none.
	/// </remarks>
	public string? InitialActiveKey { get; private set; }

	// The entries list parents before their children, so the last entry whose extent holds the caret is the innermost one.
	private static string? FindSymbolAtCaret(CodeEditor target, IReadOnlyList<OutlineEntry> entries)
	{
		TextPosition caret = target.Caret;
		string? key = null;

		for (int index = 0; index < entries.Count; index++)
		{
			if (entries[index].Range is { } extent && extent.Start <= caret && caret <= extent.End)
				key = index.ToString(CultureInfo.InvariantCulture);
		}

		return key;
	}

	/// <inheritdoc/>
	public Task AcceptAsync(QuickPickAcceptRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		// The accept selects the symbol itself, so it does not depend on the preview having run.
		if (request.Item.Tag is SymbolNavigation navigation)
			navigation.Target.SelectRange(navigation.Range);

		_previewed = null;

		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public void Preview(QuickPickItem item)
	{
		ArgumentNullException.ThrowIfNull(item);

		if (item.Tag is not SymbolNavigation navigation)
			return;

		if (!ReferenceEquals(_previewed, navigation.Target))
		{
			_previewed?.RestoreView();
			navigation.Target.SaveView();
			_previewed = navigation.Target;
		}

		navigation.Target.SelectRange(navigation.Range);
	}

	/// <summary>Restores the view that the previews of the session changed, and forgets the previewed editor.</summary>
	public void CancelPreview()
	{
		_previewed?.RestoreView();
		_previewed = null;
	}

	/// <summary>Forgets the initial active key and cancels the outline request that the stay in the mode kept.</summary>
	public void OnDeactivated()
	{
		InitialActiveKey = null;

		CancellationTokenSource? cancellation;

		lock (_outlineGate)
			cancellation = TakeOutline();

		Cancel(cancellation);
	}

	// Every query of a stay waits for one request. A request that failed or was canceled is replaced by the next query, and so is one for another text.
	private Task<IReadOnlyList<OutlineEntry>> ShareOutline(SymbolDocumentDescriptor document)
	{
		TaskCompletionSource<IReadOnlyList<OutlineEntry>> source;
		CancellationTokenSource cancellation;
		CancellationTokenSource? replaced;

		lock (_outlineGate)
		{
			if (_outline is { } current && IsSameOutline(current.Document, document) && !current.Outline.IsFaulted && !current.Outline.IsCanceled)
				return current.Outline;

			replaced = TakeOutline();
			source = new TaskCompletionSource<IReadOnlyList<OutlineEntry>>(TaskCreationOptions.RunContinuationsAsynchronously);
			cancellation = new CancellationTokenSource();

			_outline = (document, source.Task, cancellation);
		}

		// The provider and the callbacks of a token are a host's, so they run outside the lock.
		Cancel(replaced);
		_ = FetchOutlineAsync(document, source, cancellation);

		return source.Task;
	}

	private async Task FetchOutlineAsync(
		SymbolDocumentDescriptor document,
		TaskCompletionSource<IReadOnlyList<OutlineEntry>> source,
		CancellationTokenSource cancellation
	)
	{
		try
		{
			IReadOnlyList<DocumentSymbol> symbols =
				await document
					.Provider.GetDocumentSymbolsAsync(new DocumentSymbolRequest(document.DocumentUri, document.DocumentText), cancellation.Token)
					.ConfigureAwait(false)
				?? [];

			List<OutlineEntry> entries = CreateEntries(document, symbols);

			if (entries.Count == 0)
				Forget(source.Task);

			source.TrySetResult(entries);
		}
		catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
		{
			Forget(source.Task);
			source.TrySetCanceled();
		}
		catch (Exception exception)
		{
			// A request that canceled itself, such as a timeout of the provider, is a failure and not the end of the stay.
			Forget(source.Task);
			source.TrySetException(exception);
		}
	}

	// Drops the outline when it is the one that finished, so a newer outline of another text stays.
	private void Forget(Task outline)
	{
		CancellationTokenSource? cancellation = null;

		lock (_outlineGate)
		{
			if (_outline is { } current && ReferenceEquals(current.Outline, outline))
				cancellation = TakeOutline();
		}

		Cancel(cancellation);
	}

	// Callers hold the gate, and cancel the returned source after they leave it.
	private CancellationTokenSource? TakeOutline()
	{
		if (_outline is not { } current)
			return null;

		_outline = null;

		return current.Cancellation;
	}

	private static void Cancel(CancellationTokenSource? cancellation)
	{
		if (cancellation is null)
			return;

		try
		{
			cancellation.Cancel();
		}
		finally
		{
			cancellation.Dispose();
		}
	}

	// The same provider, document and text give the same outline, whichever editor shows the document.
	private static bool IsSameOutline(SymbolDocumentDescriptor first, SymbolDocumentDescriptor second)
	{
		return ReferenceEquals(first.Provider, second.Provider)
			&& string.Equals(first.DocumentUri.ToString(), second.DocumentUri.ToString(), StringComparison.Ordinal)
			&& string.Equals(first.DocumentText, second.DocumentText, StringComparison.Ordinal);
	}

	private static List<OutlineEntry> CreateEntries(SymbolDocumentDescriptor document, IReadOnlyList<DocumentSymbol> symbols)
	{
		var lineMap = TextLineMap.Build(document.DocumentText);
		var entries = new List<OutlineEntry>();

		Flatten(symbols, container: null, lineMap, entries);

		return entries;
	}

	private static void Flatten(IReadOnlyList<DocumentSymbol> symbols, string? container, TextLineMap lineMap, List<OutlineEntry> entries)
	{
		foreach (DocumentSymbol symbol in symbols)
		{
			// The name is what the user looks for, and a symbol that is a few hundred lines long would scroll its end into view instead.
			TextRange? range = symbol.SelectionRange ?? symbol.Range;

			entries.Add(
				new OutlineEntry(
					Name: symbol.Name,
					Kind: symbol.Kind,
					container,
					SelectionRange: range is { } textRange ? lineMap.GetPositionRange(textRange) : null,
					Range: symbol.Range is { } extent ? lineMap.GetPositionRange(extent) : null
				)
			);

			Flatten(symbols: symbol.Children, container: symbol.Name, lineMap, entries);
		}
	}

	private List<QuickPickItem> Rank(SymbolDocumentDescriptor document, IReadOnlyList<OutlineEntry> entries, string query)
	{
		var matcher = new SymbolQueryMatcher(query);
		var matches = new List<(int Score, int Index, QuickPickItem Item)>(entries.Count);

		Dictionary<DocumentSymbolKind, QuickPickGroup>? kindGroups = _options.GroupByKind ? CreateKindGroups(_options, entries) : null;

		for (int index = 0; index < entries.Count; index++)
		{
			OutlineEntry entry = entries[index];

			if (
				matcher.TryMatch(
					name: entry.Name,
					container: entry.Container,
					out int score,
					out IReadOnlyList<MatchRange> nameRanges,
					out IReadOnlyList<MatchRange> containerRanges
				)
			)
			{
				matches.Add(
					(
						score,
						index,
						CreateItem(document, entry, index, kindGroups, labelHighlights: nameRanges, descriptionHighlights: containerRanges)
					)
				);
			}
		}

		// The best score first, and document order among equal scores, as the symbol picker of VS Code orders its rows.
		matches.Sort(
			static (first, second) => first.Score != second.Score ? second.Score.CompareTo(first.Score) : first.Index.CompareTo(second.Index)
		);

		return [.. matches.Select(static match => match.Item)];
	}

	private QuickPickItem CreateItem(
		SymbolDocumentDescriptor document,
		OutlineEntry entry,
		int index,
		Dictionary<DocumentSymbolKind, QuickPickGroup>? kindGroups,
		IReadOnlyList<MatchRange> labelHighlights,
		IReadOnlyList<MatchRange> descriptionHighlights
	)
	{
		return new(index.ToString(CultureInfo.InvariantCulture), entry.Name)
		{
			Description = entry.Container,
			IconKey = entry.Kind.ToIconKey(),
			Group = kindGroups is null ? _symbolsGroup : kindGroups[entry.Kind],
			IsEnabled = entry.SelectionRange is not null,
			LabelHighlights = labelHighlights,
			DescriptionHighlights = descriptionHighlights,
			Tag = entry.SelectionRange is { } range ? new SymbolNavigation(document.Target, range) : null,
		};
	}

	// The separators of the grouped mode are listed alphabetically by their text, so the order of a group is the rank of its text among the kinds
	// the outline holds. The kinds are open, so a group is made for each kind that occurs, and equal texts keep the order of the identifiers.
	private static Dictionary<DocumentSymbolKind, QuickPickGroup> CreateKindGroups(
		DocumentSymbolQuickPickOptions options,
		IReadOnlyList<OutlineEntry> entries
	)
	{
		var comparer = StringComparer.Create(CultureInfo.InvariantCulture, ignoreCase: true);

		DocumentSymbolKind[] ranked =
		[
			.. entries
				.Select(static entry => entry.Kind)
				.Distinct()
				.OrderBy(kind => options.GetGroupLabel(kind) ?? string.Empty, comparer)
				.ThenBy(static kind => kind.Identifier, StringComparer.Ordinal),
		];

		var groups = new Dictionary<DocumentSymbolKind, QuickPickGroup>(ranked.Length);

		for (int rank = 0; rank < ranked.Length; rank++)
		{
			groups[ranked[rank]] = new QuickPickGroup(id: "kind:" + ranked[rank].Identifier, label: options.GetGroupLabel(ranked[rank]))
			{
				ShowCount = true,
				Order = rank,
			};
		}

		return groups;
	}

	private static QuickPickItem Hint(string text) => new("hint", text) { IsEnabled = false };

	private readonly record struct OutlineEntry(
		string Name,
		DocumentSymbolKind Kind,
		string? Container,
		TextPositionRange? SelectionRange,
		TextPositionRange? Range
	);
}
