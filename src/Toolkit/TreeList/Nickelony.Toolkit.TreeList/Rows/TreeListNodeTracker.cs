namespace Nickelony.Toolkit.TreeList;

/// <summary>Holds the nodes of a tree list by key, and loads their children from the source.</summary>
/// <remarks>
/// The tracker keeps the expand state across reloads, so a change of the source moves no expanded node,
/// selection or current row that survives it.
/// </remarks>
internal sealed class TreeListNodeTracker<TItem, TKey>
	where TKey : notnull
{
	private readonly ITreeListSource<TItem, TKey> _source;
	private readonly Comparer<TItem>? _sort;
	private readonly Dictionary<TKey, RowNode<TItem, TKey>> _nodes;
	private readonly HashSet<TKey> _expanded;
	private readonly Action _changed;
	private readonly Action<IReadOnlyList<TKey>> _removed;
	private readonly Action<Exception> _reportFault;
	private readonly Action _loadsSettled;
	private readonly CancellationToken _cancellationToken;

	private int _completingDepth;

	internal TreeListNodeTracker(
		ITreeListSource<TItem, TKey> source,
		Comparison<TItem>? sort,
		Action changed,
		Action<IReadOnlyList<TKey>> removed,
		Action<Exception> reportFault,
		Action loadsSettled,
		CancellationToken cancellationToken
	)
	{
		_source = source;
		_sort = sort is null ? null : Comparer<TItem>.Create(sort);
		_nodes = new Dictionary<TKey, RowNode<TItem, TKey>>(source.KeyComparer);
		_expanded = new HashSet<TKey>(source.KeyComparer);
		_changed = changed;
		_removed = removed;
		_reportFault = reportFault;
		_loadsSettled = loadsSettled;
		_cancellationToken = cancellationToken;
	}

	internal RowTree<TItem, TKey> Tree { get; } = new();

	/// <summary>
	/// The number of nodes whose load has not answered and still matters: a node that was collapsed, dropped or forgotten no longer counts, so a
	/// load that never answers holds back nothing once nobody waits for it. The load that is being applied counts until it ends.
	/// </summary>
	internal int PendingLoads { get; private set; }

	/// <summary>Whether the tracker is applying the answer of an asynchronous load, which another answer may nest in.</summary>
	internal bool IsCompletingLoad => _completingDepth > 0;

	internal RowNode<TItem, TKey>? FindNode(TKey key) => _nodes.GetValueOrDefault(key);

	internal bool IsNode(TKey key) => _nodes.ContainsKey(key);

	internal bool WasExpanded(TKey key) => _expanded.Contains(key);

	/// <summary>Reads the roots from the source and keeps the state of the keys that survive.</summary>
	internal void Reset() => ApplyChildren(Tree.Root, _source.GetRoots());

	/// <summary>Expands a node and loads its children when needed.</summary>
	/// <param name="node">The node to expand.</param>
	/// <param name="cancellationToken">
	/// A token that ends the wait for the children, and cancels the load when this call started it.
	/// </param>
	/// <returns>A task that completes when the children are shown, and is canceled when the token is.</returns>
	/// <remarks>
	/// The load that a call started also ends with the tracker. A node whose load the caller canceled goes back to the
	/// collapsed state, so another expand loads it again, and a call that joined that load starts a load of its own, so
	/// it ends with the children shown. A call that joined a load stops waiting when its own token is canceled, and
	/// leaves the load going.
	/// </remarks>
	internal Task ExpandAsync(RowNode<TItem, TKey> node, CancellationToken cancellationToken = default)
	{
		if (cancellationToken.IsCancellationRequested)
			return Task.FromCanceled(cancellationToken);

		if (node.IsDetached || !node.IsExpandable || node.Kind != TreeListRowKind.Item)
			return Task.CompletedTask;

		_ = _expanded.Add(node.Key);

		bool startedLoad = false;

		if (!node.AreChildrenLoaded && !node.IsLoading)
		{
			if (_source.TryGetChildren(node.Item, out IReadOnlyList<TItem> items))
			{
				ApplyChildren(node, items);
			}
			else
			{
				StartLoad(node, showLoading: true, cancellationToken);
				startedLoad = true;
			}
		}

		RowTree<TItem, TKey>.SetExpanded(node, true);
		_changed();

		if (startedLoad)
			return cancellationToken.CanBeCanceled ? WaitForOwnLoadAsync(node.LoadTask, cancellationToken) : node.LoadTask;

		return node.LoadTask.IsCompleted ? node.LoadTask : JoinAsync(node, cancellationToken);
	}

	// A load that the caller canceled ends without a fault, so the wait is where the cancellation of the caller shows. The caller waits for the
	// load that it started to settle, which a source that observes the token does at once.
	private static async Task WaitForOwnLoadAsync(Task load, CancellationToken cancellationToken)
	{
		await load.ConfigureAwait(true);

		cancellationToken.ThrowIfCancellationRequested();
	}

	// A call that joined the load of another call stops waiting when its own token is canceled. When that other call canceled its load, the node
	// is collapsed and this call still wants it expanded, so it expands again, which starts a load of its own or joins one that another joiner started.
	private async Task JoinAsync(RowNode<TItem, TKey> node, CancellationToken cancellationToken)
	{
		await node.LoadTask.WaitAsync(cancellationToken).ConfigureAwait(true);

		cancellationToken.ThrowIfCancellationRequested();

		if (!node.IsDetached && (node.IsLoadAbandoned || node.IsLoading))
			await ExpandAsync(node, cancellationToken).ConfigureAwait(true);
	}

	/// <summary>
	/// Reads the unloaded children of a node that the source holds in memory, without expanding the node, so a search
	/// can look into them.
	/// </summary>
	/// <remarks>
	/// A node whose children load on demand is left as it is.
	/// </remarks>
	internal void LoadChildrenQuietly(RowNode<TItem, TKey> node)
	{
		if (node.IsDetached || !node.IsExpandable || node.AreChildrenLoaded || node.IsLoading)
			return;

		if (_source.TryGetChildren(node.Item, out IReadOnlyList<TItem> items))
			ApplyChildren(node, items);
	}

	/// <summary>
	/// Reads the unloaded children of a node without expanding it, so a filter can look into them; the task ends
	/// when they are in the tree.
	/// </summary>
	internal Task LoadChildrenAsync(RowNode<TItem, TKey> node)
	{
		if (node.IsDetached || !node.IsExpandable || node.Kind != TreeListRowKind.Item || node.AreChildrenLoaded)
			return Task.CompletedTask;

		if (node.IsLoading)
			return JoinChildrenAsync(node);

		if (_source.TryGetChildren(node.Item, out IReadOnlyList<TItem> items))
		{
			ApplyChildren(node, items);
			return Task.CompletedTask;
		}

		StartLoad(node, showLoading: false);
		return node.LoadTask;
	}

	// The load that this call joined may end because the call that started it was canceled, which leaves no children for the filter to read, so
	// the filter loads them itself.
	private async Task JoinChildrenAsync(RowNode<TItem, TKey> node)
	{
		await node.LoadTask.ConfigureAwait(true);

		if (!node.IsDetached && (node.IsLoadAbandoned || node.IsLoading))
			await LoadChildrenAsync(node).ConfigureAwait(true);
	}

	internal void Collapse(RowNode<TItem, TKey> node)
	{
		if (node.IsDetached || node.Kind != TreeListRowKind.Item)
			return;

		_ = _expanded.Remove(node.Key);

		UncountLoads(node);
		RowTree<TItem, TKey>.SetExpanded(node, false);
		_changed();
	}

	/// <summary>
	/// Expands a node and every expandable node below it, loading what is not loaded; the walk ends where a node leaves
	/// the tree.
	/// </summary>
	internal async Task ExpandSubtreeAsync(RowNode<TItem, TKey> node, CancellationToken cancellationToken = default)
	{
		await ExpandAsync(node, cancellationToken).ConfigureAwait(true);

		foreach (RowNode<TItem, TKey> child in node.Children.ToList())
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (node.IsDetached || _cancellationToken.IsCancellationRequested)
				return;

			if (child.Kind == TreeListRowKind.Item && child.IsExpandable)
				await ExpandSubtreeAsync(child, cancellationToken).ConfigureAwait(true);
		}
	}

	/// <summary>Reloads the children of one node and keeps the state of the keys that survive.</summary>
	internal void Invalidate(RowNode<TItem, TKey> node)
	{
		if (node.IsDetached)
			return;

		if (node.IsRoot)
		{
			Reset();
			return;
		}

		node.IsExpandable = _source.HasChildren(node.Item);

		if (!node.IsExpanded)
		{
			Forget(node);
			_changed();

			return;
		}

		if (_source.TryGetChildren(node.Item, out IReadOnlyList<TItem> items))
			ApplyChildren(node, items);
		else
			StartLoad(node, showLoading: false);
	}

	/// <summary>
	/// Moves the expand state to the keys that a map gives, which maps a key
	/// that did not change to itself, and reloads the parent.
	/// </summary>
	internal void Replace(TKey oldKey, Func<TKey, TKey> map)
	{
		TKey[] moved = [.. _expanded.Where(key => !_source.KeyComparer.Equals(map(key), key))];

		foreach (TKey key in moved)
			_ = _expanded.Remove(key);

		foreach (TKey key in moved)
			_ = _expanded.Add(map(key));

		if (_nodes.TryGetValue(oldKey, out RowNode<TItem, TKey>? node) && node.Parent is { } parent)
			Invalidate(parent);
	}

	/// <summary>Inserts the row of a new item as the first child of a node whose children are loaded.</summary>
	internal RowNode<TItem, TKey> InsertPlaceholder(RowNode<TItem, TKey> parent)
	{
		RowNode<TItem, TKey> placeholder = new(item: parent.Item, key: parent.Key, parent, kind: TreeListRowKind.Placeholder);
		RowTree<TItem, TKey>.InsertChild(parent, 0, placeholder);
		_changed();

		return placeholder;
	}

	/// <summary>
	/// Removes the row of a new item; a placeholder that left the tree with its parent has no row to remove.
	/// </summary>
	internal void RemovePlaceholder(RowNode<TItem, TKey> placeholder)
	{
		if (placeholder.IsDetached)
			return;

		if (placeholder.Parent is { } parent)
			RowTree<TItem, TKey>.RemoveChild(parent, placeholder);

		placeholder.IsDetached = true;
		_changed();
	}

	// Replaces the children of a node by the items of the source. A child whose key survives keeps its node, so its expanded subtree stays; when
	// the source holds the children of such a child in memory, the new item carries them, so they replace the loaded ones.
	private void ApplyChildren(RowNode<TItem, TKey> parent, IReadOnlyList<TItem> items)
	{
		if (parent.IsDetached)
			return;

		Dictionary<TKey, RowNode<TItem, TKey>> previous = new(_source.KeyComparer);
		RowNode<TItem, TKey>? placeholder = null;

		foreach (RowNode<TItem, TKey> child in parent.Children)
		{
			if (child.Kind == TreeListRowKind.Item)
				previous[child.Key] = child;
			else if (child.Kind == TreeListRowKind.Placeholder)
				placeholder = child;
			else
				child.IsDetached = true;
		}

		IEnumerable<TItem> ordered = _sort is null ? items : items.OrderBy(item => item, _sort);

		List<RowNode<TItem, TKey>> children = [];
		List<RowNode<TItem, TKey>> toExpand = [];

		List<(RowNode<TItem, TKey> Node, IReadOnlyList<TItem> Items)> refreshed = [];

		HashSet<TKey> seen = new(_source.KeyComparer);

		foreach (TItem item in ordered)
		{
			TKey key = _source.GetKey(item);

			if (!seen.Add(key))
				continue;

			bool expandable = _source.HasChildren(item);

			if (previous.Remove(key, out RowNode<TItem, TKey>? existing))
			{
				existing.Item = item;
				existing.IsExpandable = expandable;

				if (!expandable)
				{
					RowTree<TItem, TKey>.SetExpanded(existing, false);

					if (existing.AreChildrenLoaded)
						refreshed.Add((existing, []));
				}
				else if (existing.AreChildrenLoaded && _source.TryGetChildren(item, out IReadOnlyList<TItem> inner))
				{
					refreshed.Add((existing, inner));
				}

				children.Add(existing);
				continue;
			}

			RowNode<TItem, TKey> created = new(item, key, parent, kind: TreeListRowKind.Item) { IsExpandable = expandable, IsExpanded = false };

			_nodes[key] = created;
			children.Add(created);

			if (expandable && _expanded.Contains(key))
				toExpand.Add(created);
		}

		// A child that moved from one level to another takes its key over here, before the node it left is dropped, so its selection stays.
		foreach ((RowNode<TItem, TKey> node, IReadOnlyList<TItem> inner) in refreshed)
			ApplyChildren(node, inner);

		List<TKey> removedKeys = [];

		foreach (RowNode<TItem, TKey> gone in previous.Values)
			Drop(gone, removedKeys);

		if (placeholder is not null)
			children.Insert(0, placeholder);

		RowTree<TItem, TKey>.SetChildren(parent, children);

		parent.IsLoading = false;
		parent.ErrorText = null;

		foreach (RowNode<TItem, TKey> node in toExpand)
			_ = ExpandAsync(node);

		if (removedKeys.Count > 0)
			_removed(removedKeys);

		_changed();
	}

	private void StartLoad(RowNode<TItem, TKey> node, bool showLoading, CancellationToken cancellationToken = default)
	{
		int version = ++node.LoadVersion;

		CountLoad(node);

		node.IsLoading = true;
		node.IsLoadAbandoned = false;
		node.ErrorText = null;

		if (showLoading)
			ReplaceWithSynthetic(node, TreeListRowKind.Loading);

		// A caller that cannot cancel leaves the load to the lifetime of the tracker alone.
		CancellationTokenSource? linked = cancellationToken.CanBeCanceled
			? CancellationTokenSource.CreateLinkedTokenSource(_cancellationToken, cancellationToken)
			: null;

		node.LoadTask = LoadAsync(node, version, linked, cancellationToken);
	}

	// The loads that answer one after another are counted, so a controller can report the changes of the rows that they make together instead
	// of one by one.
	private async Task LoadAsync(RowNode<TItem, TKey> node, int version, CancellationTokenSource? linked, CancellationToken cancellationToken)
	{
		try
		{
			IReadOnlyList<TItem> items = await _source.GetChildrenAsync(node.Item, linked?.Token ?? _cancellationToken).ConfigureAwait(true);

			if (node.LoadVersion == version)
				Apply(() => ApplyChildren(node, items));
		}
		catch (OperationCanceledException) when (_cancellationToken.IsCancellationRequested || cancellationToken.IsCancellationRequested)
		{
			// A load that the controller ended changes no row, because nothing waits for the children. A load that the caller canceled sends
			// the node back to the collapsed state, so the next expand loads it again. Any other cancellation is the source's own failure.
			if (!_cancellationToken.IsCancellationRequested && node.LoadVersion == version)
				Apply(() => Abandon(node));
		}
		catch (Exception exception)
		{
			_reportFault(exception);

			// A newer load owns the node, so the failure of an older one changes no row.
			if (node.LoadVersion == version)
			{
				node.IsLoading = false;
				node.ErrorText = exception.Message;

				Apply(() =>
				{
					ReplaceWithSynthetic(node, TreeListRowKind.Error);
					_changed();
				});
			}
		}
		finally
		{
			linked?.Dispose();

			// An older load that a newer one superseded leaves the count to the newer one.
			if (node.LoadVersion == version)
				UncountLoad(node);

			if (PendingLoads == 0)
				_loadsSettled();
		}
	}

	// Collapses a node whose load was canceled, and drops the loading row it showed.
	private void Abandon(RowNode<TItem, TKey> node)
	{
		Forget(node);

		node.IsLoadAbandoned = true;

		_ = _expanded.Remove(node.Key);

		RowTree<TItem, TKey>.SetExpanded(node, false);
		_changed();
	}

	private void CountLoad(RowNode<TItem, TKey> node)
	{
		if (node.IsLoadCounted)
			return;

		node.IsLoadCounted = true;
		PendingLoads++;
	}

	// A collapsed folder hides the loads below it as well, so none of them holds an answer back.
	private void UncountLoads(RowNode<TItem, TKey> node)
	{
		UncountLoad(node);

		foreach (RowNode<TItem, TKey> child in node.Children)
			UncountLoads(child);
	}

	private void UncountLoad(RowNode<TItem, TKey> node)
	{
		if (!node.IsLoadCounted)
			return;

		node.IsLoadCounted = false;
		PendingLoads--;
	}

	private void Apply(Action change)
	{
		_completingDepth++;

		try
		{
			change();
		}
		finally
		{
			_completingDepth--;
		}
	}

	private void ReplaceWithSynthetic(RowNode<TItem, TKey> node, TreeListRowKind kind)
	{
		List<TKey> removedKeys = [];

		foreach (RowNode<TItem, TKey> child in node.Children)
			Drop(child, removedKeys);

		RowTree<TItem, TKey>.SetChildren(node, [new RowNode<TItem, TKey>(item: node.Item, key: node.Key, parent: node, kind)]);
		node.AreChildrenLoaded = false;

		if (removedKeys.Count > 0)
			_removed(removedKeys);
	}

	// Drops the loaded children of a collapsed node without reporting them removed, because they may still exist in the source.
	private void Forget(RowNode<TItem, TKey> node)
	{
		List<TKey> ignored = [];

		foreach (RowNode<TItem, TKey> child in node.Children)
			Drop(child, ignored);

		node.LoadVersion++;
		node.IsLoading = false;

		UncountLoad(node);
		RowTree<TItem, TKey>.ClearChildren(node);
	}

	// Removes a node and its subtree from the lookup, unless another node has taken over a key, as a move does. The subtree keeps its links but
	// is marked detached, so a load, an expand or an edit that still holds it changes no row of the live tree.
	private void Drop(RowNode<TItem, TKey> node, List<TKey> removedKeys)
	{
		node.IsDetached = true;
		node.LoadVersion++;

		UncountLoad(node);

		foreach (RowNode<TItem, TKey> child in node.Children)
			Drop(child, removedKeys);

		if (node.Kind == TreeListRowKind.Item && _nodes.TryGetValue(node.Key, out RowNode<TItem, TKey>? current) && current == node)
		{
			_ = _nodes.Remove(node.Key);
			removedKeys.Add(node.Key);
		}
	}
}
