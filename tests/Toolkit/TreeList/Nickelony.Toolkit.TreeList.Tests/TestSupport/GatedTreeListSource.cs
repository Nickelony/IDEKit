namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>
/// A source whose children arrive when the test releases them, so a test controls the order of the answers.
/// </summary>
internal sealed class GatedTreeListSource : ITreeListSource<FakeNode, string>, ITreeListFilterSource<string>
{
	private readonly Dictionary<string, Queue<TaskCompletionSource<IReadOnlyList<FakeNode>>>> _pending = new(StringComparer.Ordinal);

	public GatedTreeListSource(IEnumerable<FakeNode> roots) => Roots = [.. roots];

	/// <summary>The items at the top level, which a test edits before it raises a change.</summary>
	public List<FakeNode> Roots { get; }

	public IEqualityComparer<string> KeyComparer { get; } = StringComparer.Ordinal;

	public event EventHandler<ItemsChangedEventArgs<string>>? ItemsChanged;

	public int LoadCount { get; private set; }

	/// <summary>The token of each load, in the order the loads started.</summary>
	public List<CancellationToken> Tokens { get; } = [];

	/// <summary>The matches that a search of the index answers at once, which a test fills.</summary>
	public List<TreeListFilterMatch<string>> FilterMatches { get; } = [];

	/// <summary>The names of the items whose children answer at once, as a source with a cache answers.</summary>
	public HashSet<string> Inline { get; } = new(StringComparer.Ordinal);

	public string GetKey(FakeNode item) => item.Name;

	public IReadOnlyList<FakeNode> GetRoots() => Roots;

	public bool HasChildren(FakeNode item) => item.IsFolder;

	public bool TryGetChildren(FakeNode item, out IReadOnlyList<FakeNode> children)
	{
		children = [];
		return false;
	}

	public ValueTask<IReadOnlyList<FakeNode>> GetChildrenAsync(FakeNode item, CancellationToken cancellationToken)
	{
		LoadCount++;
		Tokens.Add(cancellationToken);

		if (Inline.Contains(item.Name))
			return new ValueTask<IReadOnlyList<FakeNode>>(item.Children);

		TaskCompletionSource<IReadOnlyList<FakeNode>> source = new(TaskCreationOptions.RunContinuationsAsynchronously);

		if (!_pending.TryGetValue(item.Name, out Queue<TaskCompletionSource<IReadOnlyList<FakeNode>>>? queue))
			_pending[item.Name] = queue = new Queue<TaskCompletionSource<IReadOnlyList<FakeNode>>>();

		queue.Enqueue(source);

		// A source that honors its token ends a load that the token cancels, as a real one does.
		_ = cancellationToken.Register(() => source.TrySetCanceled(cancellationToken));

		return new ValueTask<IReadOnlyList<FakeNode>>(source.Task);
	}

	/// <summary>Answers the oldest outstanding load of an item with its current children.</summary>
	public void Release(FakeNode item) => _ = TakeOldest(item).TrySetResult(item.Children);

	/// <summary>Answers the newest outstanding load of an item, which an older load that is still out then trails.</summary>
	public void ReleaseNewest(FakeNode item) => _ = _pending[item.Name].Last(static source => !source.Task.IsCompleted).TrySetResult(item.Children);

	public void Fail(FakeNode item, Exception exception) => _ = TakeOldest(item).TrySetException(exception);

	// A load that its token canceled has answered already, so the next answer goes to the load that waits.
	private TaskCompletionSource<IReadOnlyList<FakeNode>> TakeOldest(FakeNode item)
	{
		Queue<TaskCompletionSource<IReadOnlyList<FakeNode>>> queue = _pending[item.Name];

		while (queue.Count > 1 && queue.Peek().Task.IsCompleted)
			_ = queue.Dequeue();

		return queue.Dequeue();
	}

	public ValueTask<IReadOnlyList<TreeListFilterMatch<string>>> FindMatchesAsync(TreeListFilterQuery query, CancellationToken cancellationToken) =>
		new(FilterMatches);

	public void RaiseChanged(ItemsChangedEventArgs<string> change) => ItemsChanged?.Invoke(this, change);
}
