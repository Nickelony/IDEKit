using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// Drives a tree or list of any items: it flattens the expanded items into rows, keeps the expand state,
/// selection and current row by key, and runs the keyboard and the inline edit.
/// </summary>
/// <typeparam name="TItem">The type of the items.</typeparam>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The controller draws nothing. An adapter reads <see cref="GetRows"/> when <see cref="StateChanged"/> is raised,
/// and reports the user's input through <see cref="ITreeListController"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The controller belongs to the thread of its dispatcher, which is the creating thread when no dispatcher is passed.
/// A change from another thread is posted to that thread, and a host without a UI thread passes
/// a <see cref="DedicatedThreadDispatcher"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A change of the source keeps the expand state, the selection and the current row of every key that survives,
/// and moves a current row whose item vanished to the nearest row.
/// </description>
/// </item>
/// </list>
/// The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/TreeListGuide.md#the-source">source section of the tree list guide</see>
/// covers the threads of the loads and changes.
/// </remarks>
public sealed class TreeListController<TItem, TKey> : ITreeListController, IDisposable
	where TKey : notnull
{
	private const string OverloadJustification =
		"The overloads take different arguments before the one optional token, so a call with the keys of the ancestors or without them never binds to the wrong one.";

	// The longest that the rows of a load that answered wait for the loads that are still out, so a slow folder never holds back the rows of the others.
	private static readonly TimeSpan s_loadPublishTimeout = TimeSpan.FromMilliseconds(50.0);

	private readonly ITreeListSource<TItem, TKey> _source;
	private readonly TreeListControllerHooks<TItem> _hooks;
	private readonly TreeListControllerOptions _options;
	private readonly IUiDispatcher _dispatcher;
	private readonly Action<Exception>? _reportFault;
	private readonly CancellationTokenSource _lifetime = new();
	private readonly TreeListNodeTracker<TItem, TKey> _nodes;
	private readonly TreeListSelectionTracker<TKey> _selection;
	private readonly TreeListEditSession<TItem, TKey>? _edit;
	private readonly TreeListTypeAheadBuffer _typeAhead;
	private readonly ITreeListDecorationSource<TKey>? _decorationSource;
	private readonly TreeListDecorationTracker<TKey>? _decorations;

	private readonly TreeListFilterTracker<TItem, TKey> _filter;

	private int _lastCurrentRowIndex = -1;

	private bool _hasDeferredPress;
	private InputModifiers _deferredPressModifiers;
	private TKey? _deferredPressKey;
	private bool _isDisposed;
	private int _batchDepth;
	private bool _isPublishPending;
	private bool _isLoadPublishPending;
	private bool _isDecorationPublishPending;
	private bool _isDecorationPublishQueued;
	private IDisposable? _loadPublishTimer;

	/// <summary>Creates a controller and reads the roots of the source.</summary>
	/// <param name="source">The items to show.</param>
	/// <param name="hooks">How the items look.</param>
	/// <param name="editPolicy">
	/// The rules of the inline edit, or <see langword="null"/> for a tree that cannot rename or create.
	/// </param>
	/// <param name="decorations">
	/// Supplies the decorations of the rows by key, or <see langword="null"/> for a tree whose rows carry
	/// only the decorations of their items.
	/// </param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="dispatcher">
	/// The dispatcher of the thread that owns the controller, which a change that the source raises
	/// on another thread is posted to, or <see langword="null"/> for a dispatcher over the synchronization context
	/// of the creating thread.
	/// </param>
	/// <param name="timeProvider">
	/// The clock of the type-ahead pause, or <see langword="null"/> for the system clock.
	/// </param>
	/// <param name="reportFault">
	/// Receives each failure the controller contained, such as a source that failed to load children.
	/// It runs on the thread of the failure and must not throw. A <see langword="null"/> value drops the failures.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="source"/> or <paramref name="hooks"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// <paramref name="dispatcher"/> is <see langword="null"/> and the creating thread has no single-threaded
	/// synchronization context.
	/// </exception>
	public TreeListController(
		ITreeListSource<TItem, TKey> source,
		TreeListControllerHooks<TItem> hooks,
		ITreeListEditPolicy<TItem, TKey>? editPolicy = null,
		ITreeListDecorationSource<TKey>? decorations = null,
		TreeListControllerOptions? options = null,
		IUiDispatcher? dispatcher = null,
		TimeProvider? timeProvider = null,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(hooks);

		_source = source;
		_hooks = hooks;
		_options = options ?? TreeListControllerOptions.Default;
		_dispatcher = dispatcher ?? CreateDispatcher();
		_reportFault = reportFault;
		_selection = new TreeListSelectionTracker<TKey>(source.KeyComparer);
		_typeAhead = new TreeListTypeAheadBuffer(timeProvider ?? TimeProvider.System, _options.TypeAheadTimeout);

		if (decorations is not null)
		{
			_decorationSource = decorations;
			_decorations = new TreeListDecorationTracker<TKey>(decorations, source as ITreeListAncestorSource<TKey>, source.KeyComparer);
		}

		_nodes = new TreeListNodeTracker<TItem, TKey>(
			source,
			sort: hooks.SortComparison,
			changed: HandleStructureChanged,
			removed: HandleNodesRemoved,
			ReportFault,
			loadsSettled: HandleLoadsSettled,
			cancellationToken: _lifetime.Token
		);

		_filter = new TreeListFilterTracker<TItem, TKey>(
			nodes: _nodes,
			selection: _selection,
			describe: hooks.DescribeItem,
			source,
			ReportFault,
			lifetimeToken: _lifetime.Token
		);

		if (editPolicy is not null)
			_edit = new TreeListEditSession<TItem, TKey>(policy: editPolicy, nodes: _nodes, describe: hooks.DescribeItem, IndexOf);

		_source.ItemsChanged += HandleSourceChanged;

		if (_decorationSource is not null)
			_decorationSource.DecorationsChanged += HandleDecorationsChanged;

		_nodes.Reset();
	}

	/// <inheritdoc/>
	public event EventHandler? StateChanged;

	/// <inheritdoc/>
	public event EventHandler? FilterInputRequested;

	/// <summary>Raised when the user activates the selected items with Enter or a double click.</summary>
	public event EventHandler<ItemsActivatedEventArgs<TKey>>? ItemsActivated;

	/// <summary>
	/// Raised when the user asks to delete the selected items; the keys leave out an item whose ancestor
	/// is in the list.
	/// </summary>
	public event EventHandler<DeleteRequestedEventArgs<TKey>>? DeleteRequested;

	/// <summary>
	/// Raised when the user asks to cut or copy the selected items, or to paste into the current one.
	/// </summary>
	/// <remarks>
	/// Without a subscriber, the controller leaves the key unused, so the window passes it on.
	/// </remarks>
	public event EventHandler<ClipboardRequestedEventArgs<TKey>>? ClipboardRequested;

	/// <inheritdoc/>
	public int Version { get; private set; }

	/// <inheritdoc/>
	public int RowCount => Filter?.Count ?? _nodes.Tree.Count;

	/// <inheritdoc/>
	public int SelectedCount => _selection.Keys.Count(key => _nodes.FindNode(key) is { } node && IndexOf(node) >= 0);

	/// <inheritdoc/>
	public TreeListEditState? Edit => _edit?.GetState();

	/// <inheritdoc/>
	public string? FilterText => _filter.Text;

	/// <inheritdoc/>
	public TreeListFilterMode FilterMode => _filter.Mode;

	/// <inheritdoc/>
	public string AccessibleName => _options.AccessibleName;

	/// <inheritdoc/>
	public string FilterAccessibleName => _options.FilterAccessibleName;

	/// <inheritdoc/>
	public TreeListSelectionMode SelectionMode => _options.SelectionMode;

	/// <summary>Compares the keys of the items, as the source does.</summary>
	internal IEqualityComparer<TKey> KeyComparer => _source.KeyComparer;

	/// <inheritdoc/>
	public int CurrentRowIndex
	{
		get
		{
			if (!_selection.HasCurrent || _selection.Current is not { } current || _nodes.FindNode(current) is not { } node)
				return -1;

			return IndexOf(node);
		}
	}

	/// <summary>The keys of the selected items in the order of their rows.</summary>
	public IReadOnlyList<TKey> SelectedKeys => [.. GetSelectedRows().Select(row => row.Key)];

	/// <summary>Returns the rows of a window of the list.</summary>
	/// <param name="start">The index of the first row.</param>
	/// <param name="count">The number of rows; fewer are returned at the end of the list.</param>
	public IReadOnlyList<TreeListRow> GetRows(int start, int count)
	{
		if (count <= 0 || start < 0 || start >= RowCount)
			return [];

		List<TreeListRow> rows = new(Math.Min(count, RowCount - start));
		int end = Math.Min(RowCount, start + count);

		// The tree walks from node to node, which costs less than a lookup of each index; a filter holds its rows in a list.
		if (Filter is null)
		{
			RowNode<TItem, TKey>? node = _nodes.Tree.GetNode(start);

			for (int index = start; index < end && node is not null; index++)
			{
				rows.Add(CreateRow(index, node));
				node = RowTree<TItem, TKey>.Next(node);
			}
		}
		else
		{
			for (int index = start; index < end; index++)
				rows.Add(CreateRow(index, NodeAt(index)));
		}

		return rows;
	}

	/// <summary>Returns what the controller knows of an item row.</summary>
	/// <param name="index">The index of the row.</param>
	/// <returns>The snapshot, or <see langword="null"/> when the index is out of range or the row is no item.</returns>
	public TreeListRowSnapshot<TItem, TKey>? GetRowSnapshot(int index) => ItemNodeAt(index) is { } node ? CreateDetail(index, node) : null;

	/// <summary>Returns the row index of an item.</summary>
	/// <param name="key">The key of the item.</param>
	/// <returns>
	/// The index, or -1 when the item is unknown, hidden below a collapsed node or hidden by the filter.
	/// </returns>
	public int FindRowIndex(TKey key)
	{
		ArgumentNullException.ThrowIfNull(key);
		return _nodes.FindNode(key) is { } node ? IndexOf(node) : -1;
	}

	/// <inheritdoc/>
	int ITreeListController.FindRowIndex(object key) => key is TKey typed ? FindRowIndex(typed) : -1;

	/// <summary>Returns the number of rows of an item and the rows below it.</summary>
	/// <param name="index">The index of the row.</param>
	internal int GetSubtreeRowCount(int index)
	{
		if (index < 0 || index >= RowCount)
			return 0;

		return Filter is { } filter ? filter.GetSubtreeRowCount(index) : _nodes.Tree.GetNode(index).RowCount;
	}

	/// <summary>Returns the ancestors of a row whose subtree ends with that row, the nearest first.</summary>
	/// <param name="index">The index of the row.</param>
	/// <remarks>
	/// An ancestor is closed when the next row sits at its depth or above it, or when the row is the last one.
	/// </remarks>
	internal IReadOnlyList<(object Key, int Depth)> GetEndingAncestors(int index)
	{
		if (ItemNodeAt(index) is not { } node)
			return [];

		int nextDepth = index + 1 < RowCount ? NodeAt(index + 1).Depth : 0;
		List<(object Key, int Depth)> closed = [];

		for (RowNode<TItem, TKey>? ancestor = node.Parent; ancestor is { IsRoot: false } && ancestor.Depth >= nextDepth; ancestor = ancestor.Parent)
			closed.Add((ancestor.Key, ancestor.Depth));

		return closed;
	}

	/// <summary>Returns the selected rows in the order of their rows.</summary>
	public IReadOnlyList<TreeListRowSnapshot<TItem, TKey>> GetSelectedRows()
	{
		List<TreeListRowSnapshot<TItem, TKey>> rows = [];

		foreach (TKey key in _selection.Keys)
		{
			if (_nodes.FindNode(key) is not { } node)
				continue;

			int index = IndexOf(node);

			if (index >= 0)
				rows.Add(CreateDetail(index, node));
		}

		rows.Sort((left, right) => left.Index.CompareTo(right.Index));
		return rows;
	}

	/// <summary>
	/// Returns the selected rows that a drag, a delete or a move carries, which are those without a selected ancestor.
	/// </summary>
	public IReadOnlyList<TreeListRowSnapshot<TItem, TKey>> GetSelectedRoots() =>
		[.. GetSelectedRows().Where(row => !HasSelectedAncestor(_nodes.FindNode(row.Key)))];

	/// <summary>Tells whether an item is one of the items or lies below one of them.</summary>
	/// <param name="key">The key of the item.</param>
	/// <param name="ancestors">The keys of the candidate ancestors.</param>
	internal bool IsSelfOrDescendant(TKey key, IReadOnlyCollection<TKey> ancestors)
	{
		HashSet<TKey> set = new(ancestors, _source.KeyComparer);

		for (RowNode<TItem, TKey>? node = _nodes.FindNode(key); node is { IsRoot: false }; node = node.Parent)
		{
			if (node.Kind == TreeListRowKind.Item && set.Contains(node.Key))
				return true;
		}

		return false;
	}

	/// <summary>Expands an item, loading its children when needed.</summary>
	/// <param name="key">The key of the item.</param>
	/// <param name="cancellationToken">A token that can cancel the expansion and the load that it started.</param>
	/// <returns>A task that completes when the children are shown.</returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled. The nodes that loaded stay, and an item whose load the call
	/// canceled is collapsed.
	/// </exception>
	/// <remarks>
	/// The call that started a load ends once the source observes the token, so a source that ignores it keeps the call
	/// waiting for its answer. A call that waits for the load of another call stops at once when its own token is canceled.
	/// </remarks>
	public Task ExpandAsync(TKey key, CancellationToken cancellationToken = default)
	{
		if (key is null)
			throw new ArgumentNullException(nameof(key));

		if (cancellationToken.IsCancellationRequested)
			return Task.FromCanceled(cancellationToken);

		return _nodes.FindNode(key) is { } node ? _nodes.ExpandAsync(node, cancellationToken) : Task.CompletedTask;
	}

	/// <summary>Expands an item and everything below it, reading every folder below the item.</summary>
	/// <param name="key">The key of the item.</param>
	/// <param name="cancellationToken">A token that can cancel the expansion and the loads that it started.</param>
	/// <returns>A task that completes when the whole subtree is expanded.</returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled. The nodes that loaded stay expanded.
	/// </exception>
	public Task ExpandSubtreeAsync(TKey key, CancellationToken cancellationToken = default)
	{
		if (key is null)
			throw new ArgumentNullException(nameof(key));

		if (cancellationToken.IsCancellationRequested)
			return Task.FromCanceled(cancellationToken);

		return _nodes.FindNode(key) is { } node ? _nodes.ExpandSubtreeAsync(node, cancellationToken) : Task.CompletedTask;
	}

	/// <summary>Collapses an item.</summary>
	/// <param name="key">The key of the item.</param>
	public void Collapse(TKey key)
	{
		ArgumentNullException.ThrowIfNull(key);

		if (_nodes.FindNode(key) is { } node)
			CollapseNode(node);
	}

	/// <summary>Expands the ancestors of an item, selects it and makes it the current row.</summary>
	/// <param name="ancestorKeys">The keys of the ancestors of the item from the top level down.</param>
	/// <param name="key">The key of the item.</param>
	/// <param name="cancellationToken">A token that can cancel the expansion of the ancestors.</param>
	/// <returns>The index of the item's row, or -1 when the item did not appear.</returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled. The ancestors that were expanded stay expanded, and nothing is selected.
	/// </exception>
	/// <remarks>
	/// This form takes the ancestors from the caller, such as the outline tree of a host that knows its own parents.
	/// <see cref="RevealAsync(TKey, CancellationToken)"/> reads them from a source that names them.
	/// </remarks>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public async Task<int> RevealAsync(IReadOnlyList<TKey> ancestorKeys, TKey key, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(ancestorKeys);

		if (key is null)
			throw new ArgumentNullException(nameof(key));

		cancellationToken.ThrowIfCancellationRequested();

		foreach (TKey ancestor in ancestorKeys)
			await ExpandAsync(ancestor, cancellationToken).ConfigureAwait(true);

		SelectKeys([key]);
		return FindRowIndex(key);
	}

	/// <summary>
	/// Expands the ancestors of an item that the source names, selects it and makes it the current row.
	/// </summary>
	/// <param name="key">The key of the item.</param>
	/// <param name="cancellationToken">A token that can cancel the expansion of the ancestors.</param>
	/// <returns>The index of the item's row, or -1 when the item did not appear.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The source does not implement <see cref="ITreeListAncestorSource{TKey}"/>.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled. The ancestors that were expanded stay expanded, and nothing is selected.
	/// </exception>
	/// <remarks>
	/// The call reads the ancestors from <see cref="ITreeListAncestorSource{TKey}.GetAncestorKeys"/> on the calling thread and then
	/// behaves as <see cref="RevealAsync(IReadOnlyList{TKey}, TKey, CancellationToken)"/> does, so a host awaits the end of the
	/// reveal. A source that names no ancestors needs the form that takes them.
	/// </remarks>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public Task<int> RevealAsync(TKey key, CancellationToken cancellationToken = default)
	{
		if (key is null)
			throw new ArgumentNullException(nameof(key));

		if (_source is not ITreeListAncestorSource<TKey> ancestors)
			throw new InvalidOperationException("The source of the tree names no ancestors. Pass them to the form of RevealAsync that takes them.");

		return RevealAsync(ancestors.GetAncestorKeys(key), key, cancellationToken);
	}

	/// <summary>Selects the items with these keys, makes the last one the current row and clears the rest of the selection.</summary>
	/// <param name="keys">
	/// The keys. A key that has no row yet stays selected
	/// and shows as soon as its row appears. In <see cref="TreeListSelectionMode.Single"/> only the last key stays,
	/// and in <see cref="TreeListSelectionMode.None"/> no key does.
	/// </param>
	/// <remarks>
	/// When the source implements <see cref="ITreeListAncestorSource{TKey}"/> and the last key has no row yet, the call starts
	/// the expansion of its ancestors and does not wait for it. A caller that needs the end of the reveal awaits
	/// <see cref="RevealAsync(TKey, CancellationToken)"/> instead.
	/// </remarks>
	public void SelectKeys(IEnumerable<TKey> keys)
	{
		ArgumentNullException.ThrowIfNull(keys);

		TKey[] list = [.. keys];

		// The mode limits the selection: none takes no key, a single item takes the last one, which is also the current row.
		TKey[] selected = _options.SelectionMode switch
		{
			TreeListSelectionMode.None => [],
			TreeListSelectionMode.Single => list.Length > 0 ? [list[^1]] : [],
			_ => list,
		};

		_selection.SelectRange(selected, additive: false);

		if (list.Length > 0)
		{
			_selection.SetCurrent(list[^1]);
			_selection.SetAnchor(list[^1]);
		}

		Publish();

		if (list.Length > 0 && _source is ITreeListAncestorSource<TKey> ancestors && _nodes.FindNode(list[^1]) is null)
			_ = RevealAncestorsAsync(ancestors.GetAncestorKeys(list[^1]));
	}

	// Expands the ancestors of a selected key that has no row yet, in order, so each level is loaded before the next is looked up.
	private async Task RevealAncestorsAsync(IReadOnlyList<TKey> ancestors)
	{
		foreach (TKey ancestor in ancestors)
		{
			if (_isDisposed)
				return;

			await ExpandAsync(ancestor).ConfigureAwait(true);
		}
	}

	/// <summary>Selects the items that a drop brought in, which the target reports as keys of any type.</summary>
	/// <param name="keys">The keys; those of another type are ignored.</param>
	internal void SelectTransferred(IEnumerable<object> keys) => SelectKeys(keys.OfType<TKey>());

	/// <summary>Starts the naming of a new item as the first child of an item.</summary>
	/// <param name="parentKey">The key of the item that receives the new one.</param>
	/// <param name="isContainer">Whether the new item is a container such as a folder.</param>
	/// <param name="cancellationToken">A token that can cancel the load of the children of the item.</param>
	/// <returns><see langword="true"/> when the box opened.</returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled. The edit that was open stays canceled and the filter stays closed.
	/// </exception>
	public async Task<bool> BeginCreateAsync(TKey parentKey, bool isContainer, CancellationToken cancellationToken = default)
	{
		if (parentKey is null)
			throw new ArgumentNullException(nameof(parentKey));

		cancellationToken.ThrowIfCancellationRequested();

		if (_edit is null || _nodes.FindNode(parentKey) is not { } parent)
			return false;

		// The new row sits in the tree as it is, and the filter would hide it.
		_filter.Close();

		bool opened = await _edit.BeginCreateAsync(parent, isContainer, cancellationToken).ConfigureAwait(true);
		Publish();

		return opened;
	}

	/// <summary>Starts the naming of a new item at the top level.</summary>
	/// <param name="isContainer">Whether the new item is a container such as a folder.</param>
	/// <param name="cancellationToken">A token that can cancel the call before the box opens.</param>
	/// <returns><see langword="true"/> when the box opened.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public async Task<bool> BeginCreateInRootAsync(bool isContainer, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (_edit is null)
			return false;

		_filter.Close();

		bool opened = await _edit.BeginCreateAsync(_nodes.Tree.Root, isContainer, cancellationToken).ConfigureAwait(true);
		Publish();

		return opened;
	}

	/// <inheritdoc/>
	public void SelectRow(int rowIndex, InputModifiers modifiers)
	{
		if (ItemNodeAt(rowIndex) is not { } node)
			return;

		_hasDeferredPress = false;
		ApplySelection(index: rowIndex, node, modifiers, keyboard: false);
		Publish();
	}

	/// <inheritdoc/>
	public bool BeginPress(int rowIndex, InputModifiers modifiers)
	{
		_hasDeferredPress = false;

		if (ItemNodeAt(rowIndex) is not { } node)
			return false;

		// A press with Shift extends the range at once. A plain press and a press with the primary modifier on a selected row of several wait,
		// because the press may start a drag of all of them, and the primary modifier is what turns that drag into a copy.
		bool waits = (modifiers & InputModifiers.Shift) == InputModifiers.None;

		if (waits && _options.SelectionMode == TreeListSelectionMode.Extended && _selection.IsSelected(node.Key) && _selection.Count > 1)
		{
			_selection.SetCurrent(node.Key);

			_hasDeferredPress = true;
			_deferredPressKey = node.Key;
			_deferredPressModifiers = modifiers & InputModifiers.Primary;

			Publish();

			return true;
		}

		ApplySelection(index: rowIndex, node, modifiers, keyboard: false);
		Publish();

		return false;
	}

	/// <inheritdoc/>
	public void CompletePress(int rowIndex, InputModifiers modifiers)
	{
		if (!_hasDeferredPress)
			return;

		_hasDeferredPress = false;

		// The row is found again by the key of the press, because answers that arrived since can have moved it from the index the view pressed.
		if (_deferredPressKey is { } key && _nodes.FindNode(key) is { } node && IndexOf(node) is >= 0 and var index)
		{
			ApplySelection(index, node, modifiers: _deferredPressModifiers, keyboard: false);
			Publish();
		}
	}

	/// <inheritdoc/>
	public void CancelPress() => _hasDeferredPress = false;

	/// <inheritdoc/>
	public void ClearSelection()
	{
		_selection.Clear();
		Publish();
	}

	/// <inheritdoc/>
	public void ToggleRow(int rowIndex)
	{
		// A filter shows every ancestor of a match expanded, so there is nothing to toggle until it clears.
		if (_filter.IsActive || ItemNodeAt(rowIndex) is not { IsExpandable: true } node)
			return;

		if (node.IsExpanded)
			CollapseNode(node);
		else
			_ = _nodes.ExpandAsync(node);
	}

	/// <inheritdoc/>
	public void ActivateRow(int rowIndex)
	{
		if (ItemNodeAt(rowIndex) is { } node)
			ItemsActivated?.Invoke(this, new ItemsActivatedEventArgs<TKey>([node.Key]));
	}

	/// <inheritdoc/>
	public bool HandleKey(TreeListKeyKind key, InputModifiers modifiers, int pageSize)
	{
		int count = RowCount;
		int currentRowIndex = CurrentRowIndex;
		int page = Math.Max(1, pageSize);

		switch (key)
		{
			case TreeListKeyKind.Up:
				return MoveCurrentRow(currentRowIndex < 0 ? count - 1 : currentRowIndex - 1, -1, modifiers);

			case TreeListKeyKind.Down:
				return MoveCurrentRow(currentRowIndex < 0 ? 0 : currentRowIndex + 1, 1, modifiers);

			case TreeListKeyKind.PageUp:
				return MoveCurrentRow(currentRowIndex < 0 ? 0 : currentRowIndex - page, -1, modifiers);

			case TreeListKeyKind.PageDown:
				return MoveCurrentRow(currentRowIndex < 0 ? 0 : currentRowIndex + page, 1, modifiers);

			case TreeListKeyKind.Home:
				return MoveCurrentRow(0, 1, modifiers);

			case TreeListKeyKind.End:
				return MoveCurrentRow(count - 1, -1, modifiers);

			case TreeListKeyKind.Left:
				return HandleLeft(currentRowIndex);

			case TreeListKeyKind.Right:
				return HandleRight(currentRowIndex);

			case TreeListKeyKind.Space:
				return HandleSpace(currentRowIndex, modifiers);

			case TreeListKeyKind.Enter:
				return HandleEnter(currentRowIndex);

			case TreeListKeyKind.Rename:
				return BeginRename();

			case TreeListKeyKind.Delete:
				return HandleDelete(currentRowIndex);

			case TreeListKeyKind.Cut:
				return HandleClipboard(TreeListClipboardKind.Cut, currentRowIndex);

			case TreeListKeyKind.Copy:
				return HandleClipboard(TreeListClipboardKind.Copy, currentRowIndex);

			case TreeListKeyKind.Paste:
				return HandleClipboard(TreeListClipboardKind.Paste, currentRowIndex);

			case TreeListKeyKind.ExpandSubtree:
				return HandleExpandSubtree(currentRowIndex);

			case TreeListKeyKind.SelectAll:
				return HandleSelectAll();

			case TreeListKeyKind.Filter:
				BeginFilter();
				return true;

			case TreeListKeyKind.Escape:
				if (_edit is { IsActive: true })
				{
					CancelEdit();
					return true;
				}

				if (FilterText is null)
					return false;

				ClearFilter();
				return true;

			default:
				return false;
		}
	}

	/// <inheritdoc/>
	public bool HandleTextInput(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		if (text.Length == 0 || RowCount == 0 || _edit is { IsActive: true })
			return false;

		string typed = _typeAhead.Append(text);
		int start = CurrentRowIndex;

		// One character typed again moves on to the next match, while a longer prefix keeps the current row when it still matches.
		bool cycles = typed.Length == 1 || _typeAhead.IsRepeatedCharacter;
		int found = FindRowStartingWith(cycles ? typed[..1] : typed, cycles ? start + 1 : Math.Max(start, 0));

		if (found < 0)
			return false;

		ApplySelection(index: found, node: NodeAt(found), modifiers: InputModifiers.None, keyboard: true);
		Publish();

		return true;
	}

	/// <inheritdoc/>
	public bool BeginRename()
	{
		int currentRowIndex = CurrentRowIndex;

		if (_edit is null || currentRowIndex < 0 || ItemNodeAt(currentRowIndex) is not { } node || !_edit.BeginRename(node))
			return false;

		Publish();
		return true;
	}

	/// <inheritdoc/>
	public void SetEditText(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		_edit?.SetText(text);
		Publish();
	}

	/// <inheritdoc/>
	public void CycleEditSelection()
	{
		_edit?.CycleSelection();
		Publish();
	}

	/// <inheritdoc/>
	public async Task<TreeListEditOutcome> CommitEditAsync(string text, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(text);

		if (_edit is null)
			return TreeListEditOutcome.Ignored;

		(TreeListEditOutcome outcome, TreeListEditResult? result) = await _edit.CommitAsync(text, cancellationToken).ConfigureAwait(true);

		if (result is { Outcome: TreeListEditOutcome.Committed, Key: TKey key })
			SelectKeys([key]);
		else
			Publish();

		return outcome;
	}

	/// <inheritdoc/>
	public void CancelEdit()
	{
		_edit?.Cancel();
		Publish();
	}

	/// <inheritdoc/>
	public void BeginFilter()
	{
		_filter.Open();
		Publish();

		FilterInputRequested?.Invoke(this, EventArgs.Empty);
	}

	/// <inheritdoc/>
	public void SetFilterText(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		if (text == FilterText)
			return;

		ApplyFilter(text);
	}

	/// <inheritdoc/>
	public void SetFilterMode(TreeListFilterMode mode)
	{
		if (!Enum.IsDefined(mode))
			throw new ArgumentOutOfRangeException(nameof(mode), mode, "The mode must be a defined value.");

		if (mode == FilterMode)
			return;

		_filter.Mode = mode;

		// A mode that changes while no text filters has nothing to match yet, and the text that comes next reads the mode.
		if (FilterText is { Length: > 0 } text)
			ApplyFilter(text);
	}

	private void ApplyFilter(string text)
	{
		_filter.Apply(text);

		// A current row that is hidden leaves the keyboard with nothing to move, so the first match takes it; the selection stays as the user left it.
		if (_filter.Rows is { Count: > 0 } filtered && CurrentRowIndex < 0)
		{
			TKey first = filtered.GetNode(Math.Max(0, filtered.FirstMatchIndex)).Key;

			_selection.SetCurrent(first);
			_filter.NoteCurrentMoved(first);
		}

		Publish();

		if (text.Length > 0)
			_filter.StartSearch(text, _isDisposed);
	}

	/// <inheritdoc/>
	public void ClearFilter()
	{
		_filter.Close();
		Publish();
	}

	/// <summary>Stops listening to the source and cancels the loads in flight.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_source.ItemsChanged -= HandleSourceChanged;

		if (_decorationSource is not null)
			_decorationSource.DecorationsChanged -= HandleDecorationsChanged;

		_edit?.Cancel();

		_filter.CancelSearch();
		_loadPublishTimer?.Dispose();
		_lifetime.Cancel();

		_lifetime.Dispose();
	}

	private TreeListRow CreateRow(int index, RowNode<TItem, TKey> node)
	{
		object? ownerKey = node.Parent is { IsRoot: false } ? node.Key : null;

		switch (node.Kind)
		{
			case TreeListRowKind.Item:
				TreeListItemDescriptor descriptor = _hooks.DescribeItem(node.Item);

				(int position, int size) = GetPositionInSet(index, node);

				return new TreeListRow(index, Key: node.Key, Kind: TreeListRowKind.Item, Depth: node.Depth, descriptor)
				{
					PositionInSet = position,
					SizeOfSet = size,
					IsExpandable = IsExpandableInView(node),
					IsExpanded = IsExpandedInView(node),
					IsSelected = _selection.IsSelected(node.Key),
					IsCurrent = _selection.IsCurrent(node.Key),
					Decoration = _decorations is { } decorations ? decorations.Resolve(node.Key, descriptor.Decoration) : descriptor.Decoration,
					MatchRanges = Filter is { } filter ? filter.GetMatchRanges(index) : [],
				};

			case TreeListRowKind.Placeholder:
				return new TreeListRow(
					index,
					Key: ownerKey,
					Kind: TreeListRowKind.Placeholder,
					Depth: node.Depth,
					Descriptor: new TreeListItemDescriptor(string.Empty) { IsContainer = Edit?.IsContainer ?? false }
				);

			case TreeListRowKind.Loading:
				return new TreeListRow(
					index,
					Key: ownerKey,
					Kind: TreeListRowKind.Loading,
					Depth: node.Depth,
					Descriptor: new TreeListItemDescriptor(_options.LoadingText)
				);

			default:
				return new TreeListRow(
					index,
					Key: ownerKey,
					Kind: TreeListRowKind.Error,
					Depth: node.Depth,
					Descriptor: new TreeListItemDescriptor(_options.ErrorText) { Tooltip = node.Parent?.ErrorText }
				);
		}
	}

	// The siblings are the item rows under the parent, which the filter narrows. A placeholder is the only other kind
	// that shares a parent with items, and it is always the first child.
	private (int Position, int Size) GetPositionInSet(int index, RowNode<TItem, TKey> node)
	{
		if (Filter is { } filter)
			return (filter.GetPositionInSet(index), filter.GetSizeOfSet(index));

		if (node.Parent is not { } parent)
			return (1, 1);

		List<RowNode<TItem, TKey>> siblings = parent.Children;
		int placeholders = siblings.Count > 0 && siblings[0].Kind == TreeListRowKind.Placeholder ? 1 : 0;

		return (node.IndexInParent + 1 - placeholders, siblings.Count - placeholders);
	}

	private TreeListRowSnapshot<TItem, TKey> CreateDetail(int index, RowNode<TItem, TKey> node)
	{
		return new(index, Item: node.Item, Key: node.Key, Depth: node.Depth, Descriptor: _hooks.DescribeItem(node.Item))
		{
			HasParent = node.Parent is { IsRoot: false },
			ParentKey = node.Parent is { IsRoot: false } parent ? parent.Key : default,
			IsExpandable = IsExpandableInView(node),
			IsExpanded = IsExpandedInView(node),
		};
	}

	private RowNode<TItem, TKey>? ItemNodeAt(int index) =>
		index >= 0 && index < RowCount && NodeAt(index) is { Kind: TreeListRowKind.Item } node ? node : null;

	private bool HasSelectedAncestor(RowNode<TItem, TKey>? node)
	{
		for (RowNode<TItem, TKey>? ancestor = node?.Parent; ancestor is { IsRoot: false }; ancestor = ancestor.Parent)
		{
			if (_selection.IsSelected(ancestor.Key))
				return true;
		}

		return false;
	}

	// Applies a click or a key press to the selection. The primary modifier toggles on a click and only moves the current row on a key, shift extends from the anchor.
	private void ApplySelection(int index, RowNode<TItem, TKey> node, InputModifiers modifiers, bool keyboard)
	{
		TKey key = node.Key;

		bool primary = (modifiers & InputModifiers.Primary) != InputModifiers.None;
		bool shift = (modifiers & InputModifiers.Shift) != InputModifiers.None;

		if (_options.SelectionMode == TreeListSelectionMode.None || (keyboard && primary && !shift))
		{
			_selection.SetCurrent(key);
			return;
		}

		bool anchorVisible = _selection.HasAnchor && _selection.Anchor is { } anchor && FindRowIndex(anchor) >= 0;

		if (_options.SelectionMode == TreeListSelectionMode.Extended && shift && anchorVisible && _selection.Anchor is { } rangeAnchor)
		{
			SelectRange(FindRowIndex(rangeAnchor), index, additive: primary);
			_selection.SetCurrent(key);

			return;
		}

		if (_options.SelectionMode == TreeListSelectionMode.Extended && primary)
			_selection.Toggle(key);
		else
			_selection.Select(key, additive: false);

		_selection.SetAnchor(key);
		_selection.SetCurrent(key);
	}

	private void SelectRange(int fromIndex, int toIndex, bool additive)
	{
		int low = Math.Min(fromIndex, toIndex);
		int high = Math.Max(fromIndex, toIndex);

		List<TKey> keys = [];

		for (int index = low; index <= high; index++)
		{
			if (NodeAt(index) is { Kind: TreeListRowKind.Item } node)
				keys.Add(node.Key);
		}

		_selection.SelectRange(keys, additive);
	}

	// Moves the current row to the nearest item row from a target in a direction: with shift it extends the selection, with the primary modifier it keeps it.
	private bool MoveCurrentRow(int target, int direction, InputModifiers modifiers)
	{
		int count = RowCount;

		if (count == 0)
			return false;

		int index = Math.Clamp(target, 0, count - 1);
		RowNode<TItem, TKey> node = NodeAt(index);

		while (node.Kind != TreeListRowKind.Item)
		{
			index += direction;

			if (index < 0 || index >= count)
				return false;

			node = NodeAt(index);
		}

		ApplySelection(index, node, modifiers, keyboard: true);
		Publish();

		return true;
	}

	private bool HandleLeft(int currentRowIndex)
	{
		if (ItemNodeAt(currentRowIndex) is not { } node)
			return false;

		if (!_filter.IsActive && node.IsExpandable && node.IsExpanded)
		{
			CollapseNode(node);
			return true;
		}

		if (node.Parent is not { IsRoot: false } parent)
			return false;

		ApplySelection(index: IndexOf(parent), node: parent, modifiers: InputModifiers.None, keyboard: true);
		Publish();

		return true;
	}

	private bool HandleRight(int currentRowIndex)
	{
		if (ItemNodeAt(currentRowIndex) is not { } node)
			return false;

		// A filter shows a node with kept descendants as expanded, so the right key goes to the first of them.
		if (Filter is { } filter)
			return filter.HasChildren(node) && MoveCurrentRow(currentRowIndex + 1, 1, InputModifiers.None);

		if (!node.IsExpandable)
			return false;

		if (!node.IsExpanded)
		{
			_ = _nodes.ExpandAsync(node);
			return true;
		}

		return node.Children.Count > 0 && node.Children[0].Kind == TreeListRowKind.Item && MoveCurrentRow(currentRowIndex + 1, 1, InputModifiers.None);
	}

	private bool HandleSpace(int currentRowIndex, InputModifiers modifiers)
	{
		if ((modifiers & InputModifiers.Primary) == InputModifiers.None || _options.SelectionMode != TreeListSelectionMode.Extended)
			return false;

		if (ItemNodeAt(currentRowIndex) is not { } node)
			return false;

		_selection.Toggle(node.Key);
		_selection.SetAnchor(node.Key);
		Publish();

		return true;
	}

	private bool HandleEnter(int currentRowIndex)
	{
		IReadOnlyList<TKey> keys = GetActionKeys(currentRowIndex, rootsOnly: false);

		if (keys.Count == 0)
			return false;

		ItemsActivated?.Invoke(this, new ItemsActivatedEventArgs<TKey>(keys));
		return true;
	}

	private bool HandleDelete(int currentRowIndex)
	{
		IReadOnlyList<TKey> keys = GetActionKeys(currentRowIndex, rootsOnly: true);

		if (keys.Count == 0)
			return false;

		DeleteRequested?.Invoke(this, new DeleteRequestedEventArgs<TKey>(keys));
		return true;
	}

	private bool HandleClipboard(TreeListClipboardKind kind, int currentRowIndex)
	{
		if (ClipboardRequested is not { } handler)
			return false;

		IReadOnlyList<TKey> keys =
			kind == TreeListClipboardKind.Paste
				? ItemNodeAt(currentRowIndex) is { } node
					? [node.Key]
					: []
				: GetActionKeys(currentRowIndex, rootsOnly: true);

		if (keys.Count == 0 && kind != TreeListClipboardKind.Paste)
			return false;

		handler(this, new ClipboardRequestedEventArgs<TKey>(kind, keys));
		return true;
	}

	private bool HandleExpandSubtree(int currentRowIndex)
	{
		if (_filter.IsActive || ItemNodeAt(currentRowIndex) is not { IsExpandable: true } node)
			return false;

		_ = _nodes.ExpandSubtreeAsync(node);
		return true;
	}

	private bool HandleSelectAll()
	{
		if (_options.SelectionMode != TreeListSelectionMode.Extended || RowCount == 0)
			return false;

		SelectRange(0, RowCount - 1, additive: false);
		Publish();

		return true;
	}

	private IReadOnlyList<TKey> GetActionKeys(int currentRowIndex, bool rootsOnly)
	{
		IReadOnlyList<TreeListRowSnapshot<TItem, TKey>> rows = rootsOnly ? GetSelectedRoots() : GetSelectedRows();

		if (rows.Count > 0)
			return [.. rows.Select(row => row.Key)];

		return ItemNodeAt(currentRowIndex) is { } node ? [node.Key] : [];
	}

	private int FindRowStartingWith(string prefix, int startIndex)
	{
		int count = RowCount;

		for (int offset = 0; offset < count; offset++)
		{
			int index = (Math.Max(startIndex, 0) + offset) % count;
			RowNode<TItem, TKey> node = NodeAt(index);

			if (node.Kind == TreeListRowKind.Item && _hooks.DescribeItem(node.Item).Label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
				return index;
		}

		return -1;
	}

	// Collapsing hides the rows below the node, so the selection below it goes and a current row below it moves to the node.
	private void CollapseNode(RowNode<TItem, TKey> node)
	{
		bool isCurrentBelow = false;

		foreach (RowNode<TItem, TKey> descendant in EnumerateDescendants(node))
		{
			if (descendant.Kind != TreeListRowKind.Item)
				continue;

			_ = _selection.Remove(descendant.Key);
			isCurrentBelow |= _selection.IsCurrent(descendant.Key);
		}

		if (isCurrentBelow)
		{
			_selection.SetCurrent(node.Key);
			_selection.SetAnchor(node.Key);
		}

		_nodes.Collapse(node);
	}

	private static IEnumerable<RowNode<TItem, TKey>> EnumerateDescendants(RowNode<TItem, TKey> node)
	{
		foreach (RowNode<TItem, TKey> child in node.Children)
		{
			yield return child;

			foreach (RowNode<TItem, TKey> descendant in EnumerateDescendants(child))
				yield return descendant;
		}
	}

	private static SynchronizationContextDispatcher CreateDispatcher()
	{
		try
		{
			return new SynchronizationContextDispatcher();
		}
		catch (InvalidOperationException exception)
		{
			throw new InvalidOperationException(
				"A tree list controller belongs to the thread that creates it, and that thread needs a single-threaded synchronization context. "
					+ "Create the controller on the UI thread of the host, pass a dispatcher, or install a pump of your own on the thread first; the base "
					+ "SynchronizationContext type posts to the thread pool and does not qualify.",

				exception
			);
		}
	}

	private void HandleSourceChanged(object? sender, ItemsChangedEventArgs<TKey> change)
	{
		if (_isDisposed)
			return;

		if (!_dispatcher.CheckAccess())
		{
			_dispatcher.Post(() => ApplySourceChange(change));
			return;
		}

		ApplySourceChange(change);
	}

	// A decoration changes no row of the tree, so the controller only paints its rows again.
	private void HandleDecorationsChanged(object? sender, EventArgs e)
	{
		if (_isDisposed)
			return;

		if (!_dispatcher.CheckAccess())
		{
			_dispatcher.Post(ApplyDecorationsChange);
			return;
		}

		ApplyDecorationsChange();
	}

	private void ApplyDecorationsChange()
	{
		if (_isDisposed)
			return;

		// The decorations read afresh at once, and the view is told once for the changes that come together, such as the badges of a status that
		// changed for many items, each of which the source reports.
		_decorations?.Invalidate();
		_isDecorationPublishPending = true;

		if (_isDecorationPublishQueued)
			return;

		_isDecorationPublishQueued = true;

		_dispatcher.Post(
			() =>
			{
				_isDecorationPublishQueued = false;

				if (_isDecorationPublishPending)
					Publish();
			}
		);
	}

	// A change of the source reloads and expands many nodes, and each of them reports a change of the rows, so the view reads the rows once, after the last.
	private void ApplySourceChange(ItemsChangedEventArgs<TKey> change)
	{
		if (_isDisposed)
			return;

		_batchDepth++;

		try
		{
			ApplyChange(change);
		}
		finally
		{
			if (--_batchDepth == 0 && _isPublishPending)
			{
				_isPublishPending = false;
				Publish();
			}
		}
	}

	private void ApplyChange(ItemsChangedEventArgs<TKey> change)
	{
		switch (change.Kind)
		{
			case TreeListChangeKind.Reset:
				_nodes.Reset();
				break;

			case TreeListChangeKind.Invalidated:
				if (_nodes.FindNode(change.Key) is { } node)
					_nodes.Invalidate(node);

				break;

			case TreeListChangeKind.Replaced:
				Func<TKey, TKey> map = change.KeyMap ?? (key => _source.KeyComparer.Equals(key, change.Key) ? change.NewKey : key);

				_selection.Rekey(map);
				_nodes.Replace(change.Key, map);
				break;
		}
	}

	// The vanished items leave the selection, and a current row that vanished moves to the row that now sits where it was.
	private void HandleNodesRemoved(IReadOnlyList<TKey> keys)
	{
		bool isCurrentLost = false;

		foreach (TKey key in keys)
		{
			_ = _selection.Remove(key);
			isCurrentLost |= _selection.IsCurrent(key);

			if (_selection.IsAnchor(key))
				_selection.ClearAnchor();
		}

		if (!isCurrentLost)
			return;

		_selection.ClearCurrent();

		if (RowCount == 0)
			return;

		int index = Math.Clamp(_lastCurrentRowIndex, 0, RowCount - 1);

		for (int offset = 0; offset < RowCount; offset++)
		{
			foreach (int candidate in new[] { index - offset, index + offset })
			{
				if (ItemNodeAt(candidate) is { } node)
				{
					_selection.SetCurrent(node.Key);
					return;
				}
			}
		}
	}

	/// <summary>
	/// The rows that the filter keeps,
	/// rebuilt when the tree changed since; <see langword="null"/> while no text filters.
	/// </summary>
	private FilteredRowList<TItem, TKey>? Filter => _filter.Rows;

	// The tree reports every change of its rows here. The walk of a filter loads children and so reports changes too, which need no answer: its
	// own result already reflects them.
	private void HandleStructureChanged()
	{
		if (!_filter.MarkStale())
			return;

		// A batch publishes once at its end, and the filter is already stale, so a read in between sees the new rows.
		if (_batchDepth > 0)
			_isPublishPending = true;
		else if (_nodes.IsCompletingLoad && _nodes.PendingLoads > 1)
			DeferLoadPublish();
		else
			Publish();
	}

	// The folders that a reload expands answer one by one, each from its own read. The rows that an answer changes are published once the loads that
	// are still out have answered, or after a short delay, and a read of the rows in between sees them already.
	private void DeferLoadPublish()
	{
		_isLoadPublishPending = true;
		_loadPublishTimer ??= _dispatcher.Schedule(s_loadPublishTimeout, HandleLoadPublishTimeout);
	}

	private void HandleLoadPublishTimeout()
	{
		_loadPublishTimer = null;

		if (_isLoadPublishPending)
			Publish();
	}

	private void HandleLoadsSettled()
	{
		if (!_isLoadPublishPending)
			return;

		// A source change in progress publishes once at its end, which is the publish that the held answers wait for.
		if (_batchDepth > 0)
			_isPublishPending = true;
		else
			Publish();
	}

	private int IndexOf(RowNode<TItem, TKey> node) => Filter is { } filter ? filter.IndexOf(node) : _nodes.Tree.IndexOf(node);

	private RowNode<TItem, TKey> NodeAt(int index) => Filter is { } filter ? filter.GetNode(index) : _nodes.Tree.GetNode(index);

	private bool IsExpandableInView(RowNode<TItem, TKey> node) => Filter is { } filter ? filter.HasChildren(node) : node.IsExpandable;

	private bool IsExpandedInView(RowNode<TItem, TKey> node) => Filter is { } filter ? filter.HasChildren(node) : node.IsExpanded;

	private void Publish()
	{
		if (_isDisposed)
			return;

		_isLoadPublishPending = false;
		_isDecorationPublishPending = false;

		_loadPublishTimer?.Dispose();
		_loadPublishTimer = null;

		_edit?.CancelIfRowGone();

		Version++;
		_lastCurrentRowIndex = CurrentRowIndex;

		StateChanged?.Invoke(this, EventArgs.Empty);
	}

	private void ReportFault(Exception exception)
	{
		try
		{
			_reportFault?.Invoke(exception);
		}
		catch (Exception)
		{
			// The contract of the callback is that it does not throw, and a fault in the fault report has nowhere to go.
		}
	}
}
