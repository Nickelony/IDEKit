namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// Owns the filter of a tree list: its text and mode, the rows it keeps, the search in unloaded folders, and the
/// current row of its first match.
/// </summary>
/// <remarks>
/// <para>
/// The tracker rebuilds the kept rows when the tree changed since, and keeps the token source of the search,
/// so the controller forwards the commands of the filter and reads the rows. The members belong to the thread
/// of the controller.
/// </para>
/// </remarks>
internal sealed class TreeListFilterTracker<TItem, TKey>(
	TreeListNodeTracker<TItem, TKey> nodes,
	TreeListSelectionTracker<TKey> selection,
	Func<TItem, TreeListItemDescriptor> describe,
	ITreeListSource<TItem, TKey> source,
	Action<Exception> reportFault,
	CancellationToken lifetimeToken
)
	where TKey : notnull
{
	private TreeListFilterMatcher? _matcher;
	private (bool HadCurrent, TKey? Current) _currentBefore;
	private ValueTuple<TKey>? _currentOfFilter;
	private FilteredRowList<TItem, TKey>? _kept;
	private CancellationTokenSource? _search;

	private bool _isStale;
	private bool _isBuilding;

	// The text and the mode of the last build, and whether the tree changed since, so a longer text can narrow the rows instead of walking the tree.
	private string? _builtText;
	private TreeListFilterMode _builtMode;
	private bool _hasTreeChanged;

	/// <summary>
	/// The text of the filter box, or <see langword="null"/> while the box is closed; an empty text keeps every row.
	/// </summary>
	internal string? Text { get; private set; }

	/// <summary>How the text matches the label of a row.</summary>
	internal TreeListFilterMode Mode { get; set; }

	/// <summary>Whether a text filters, so the rows of the tree are not the rows of the list.</summary>
	internal bool IsActive => _kept is not null;

	/// <summary>
	/// The rows that the filter keeps,
	/// rebuilt when the tree changed since; <see langword="null"/> while no text filters.
	/// </summary>
	internal FilteredRowList<TItem, TKey>? Rows
	{
		get
		{
			if (_kept is { } kept && _matcher is { } matcher && _isStale)
				Rebuild(kept, matcher);

			return _kept;
		}
	}

	/// <summary>Opens the box with no text when it is closed.</summary>
	internal void Open() => Text ??= string.Empty;

	/// <summary>Starts filtering by a text, or keeps every row for an empty one.</summary>
	/// <param name="text">The text.</param>
	internal void Apply(string text)
	{
		if (_kept is null && text.Length > 0)
		{
			_currentBefore = (selection.HasCurrent, selection.Current);
			_currentOfFilter = null;
		}

		Text = text;

		if (text.Length == 0)
			_builtText = null;

		_kept = text.Length == 0 ? null : _kept ?? new FilteredRowList<TItem, TKey>();
		_matcher = text.Length == 0 ? null : new TreeListFilterMatcher(new TreeListFilterQuery(text, Mode));
		_isStale = true;

		CancelSearch();
	}

	/// <summary>Notes that the filter made a row the current row, so closing the filter can give it back.</summary>
	/// <param name="key">The key of the row.</param>
	internal void NoteCurrentMoved(TKey key) => _currentOfFilter = ValueTuple.Create(key);

	/// <summary>Closes the filter box and shows every row again.</summary>
	internal void Close()
	{
		// A current row that the filter moved to its first match goes back to the row it left, or goes away when there was none, unless the user
		// moved it since.
		if (_currentOfFilter is { Item1: var auto } && selection.IsCurrent(auto))
		{
			if (_currentBefore is { HadCurrent: true, Current: { } before })
				selection.SetCurrent(before);
			else
				selection.ClearCurrent();
		}

		_currentOfFilter = null;
		Text = null;

		_kept = null;
		_matcher = null;
		_builtText = null;
		_isStale = false;

		CancelSearch();
		RevealCurrent();
	}

	/// <summary>Notes that the tree changed, so the next read of the rows rebuilds them.</summary>
	/// <returns>
	/// <see langword="false"/> while the filter walks the tree itself, whose own result already reflects the changes
	/// that the walk reports; otherwise, <see langword="true"/>.
	/// </returns>
	internal bool MarkStale()
	{
		if (_isBuilding)
			return false;

		_isStale = true;
		_hasTreeChanged = true;

		return true;
	}

	// A source with an index finds the matches in folders that were never loaded; their ancestors load without expanding, so the rows of the matches
	// appear as the loads finish and the expand state stays as the user left it.
	internal void StartSearch(string text, bool isDisposed)
	{
		if (source is not ITreeListFilterSource<TKey> finder || isDisposed)
			return;

		var search = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);

		_search = search;
		_ = SearchAsync(finder, new TreeListFilterQuery(text, Mode), search.Token);
	}

	/// <summary>Cancels the search in flight.</summary>
	internal void CancelSearch()
	{
		if (_search is not { } search)
			return;

		_search = null;

		search.Cancel();
		search.Dispose();
	}

	private void Rebuild(FilteredRowList<TItem, TKey> kept, TreeListFilterMatcher matcher)
	{
		_isBuilding = true;

		// A text that extends the last one matches a subset of its labels, and a tree that is unchanged still holds the rows of that match. The built text
		// is forgotten until the walk returns, so a walk that throws leaves a partial list that nothing narrows.
		string? built = _builtText;

		_builtText = null;

		bool narrows =
			!_hasTreeChanged
			&& built is not null
			&& _builtMode == Mode
			&& Text is { } text
			&& text.StartsWith(built, StringComparison.Ordinal)
			&& TreeListFilterMatcher.IsExtensionNarrower(new TreeListFilterQuery(built, Mode));

		try
		{
			if (narrows)
				kept.Narrow(describe, matcher);
			else
				kept.Build(nodes, describe, matcher);
		}
		finally
		{
			_isBuilding = false;
		}

		_builtText = Text;
		_builtMode = Mode;
		_hasTreeChanged = false;
		_isStale = false;
	}

	private async Task SearchAsync(ITreeListFilterSource<TKey> finder, TreeListFilterQuery query, CancellationToken cancellationToken)
	{
		try
		{
			IReadOnlyList<TreeListFilterMatch<TKey>> matches = await finder.FindMatchesAsync(query, cancellationToken).ConfigureAwait(true);
			await Task.WhenAll(matches.Select(match => LoadAncestorsAsync(match.AncestorKeys, cancellationToken))).ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
			// The text changed, the filter closed or the controller was disposed, so nothing waits for these matches.
		}
		catch (Exception exception)
		{
			reportFault(exception);
		}
	}

	// Loads the levels top down, so each is in the tree before the next is looked up; a key that names no node, such as a folder inside a compact row, is skipped.
	private async Task LoadAncestorsAsync(IReadOnlyList<TKey> ancestors, CancellationToken cancellationToken)
	{
		foreach (TKey ancestor in ancestors)
		{
			if (cancellationToken.IsCancellationRequested)
				return;

			if (nodes.FindNode(ancestor) is { } node)
				await nodes.LoadChildrenAsync(node).ConfigureAwait(true);
		}
	}

	// A current row that the user moved to a row inside a folder that is collapsed in the tree stays in view, so the filter does not take
	// the place away.
	private void RevealCurrent()
	{
		if (!selection.HasCurrent || selection.Current is not { } current || nodes.FindNode(current) is not { } node || nodes.Tree.IndexOf(node) >= 0)
			return;

		Stack<RowNode<TItem, TKey>> ancestors = new();

		for (RowNode<TItem, TKey>? ancestor = node.Parent; ancestor is { IsRoot: false }; ancestor = ancestor.Parent)
			ancestors.Push(ancestor);

		while (ancestors.Count > 0)
			_ = nodes.ExpandAsync(ancestors.Pop());
	}
}
