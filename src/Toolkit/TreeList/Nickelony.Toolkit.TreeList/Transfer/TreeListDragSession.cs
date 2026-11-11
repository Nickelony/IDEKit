namespace Nickelony.Toolkit.TreeList;

/// <summary>One drag of items out of a tree, with the typed items that any tree of the process can read at the drop.</summary>
public sealed class TreeListDragSession
{
	private readonly TaskCompletionSource<TransferResult> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly Action<TreeListDragSession, TransferResult>? _completed;

	private int _isCompleted;

	internal TreeListDragSession(
		Guid sourceId,
		string sourceKind,
		Type itemType,
		IReadOnlyList<object> items,
		IReadOnlyList<object> keys,
		TransferEffects allowedEffects,
		string label,
		IReadOnlyList<string> filePaths,
		Action<TreeListDragSession, TransferResult>? completed
	)
	{
		SourceId = sourceId;
		SourceKind = sourceKind;
		ItemType = itemType;
		Items = items;
		Keys = keys;
		AllowedEffects = allowedEffects;
		Label = label;
		FilePaths = filePaths;

		_completed = completed;
	}

	/// <summary>The id of the session, which the descriptor in the data of the operating system carries.</summary>
	public Guid SessionId { get; } = Guid.NewGuid();

	/// <summary>The id of the tree that started the drag.</summary>
	public Guid SourceId { get; }

	/// <summary>The host's name for the kind of items the source holds, which a target tree reads to decide whether it accepts them.</summary>
	public string SourceKind { get; }

	/// <summary>The type of the items.</summary>
	public Type ItemType { get; }

	/// <summary>The dragged items in the order of their rows, without an item whose ancestor is dragged too.</summary>
	public IReadOnlyList<object> Items { get; }

	/// <summary>The keys of <see cref="Items"/>.</summary>
	public IReadOnlyList<object> Keys { get; }

	/// <summary>What the source lets a target do with the items.</summary>
	public TransferEffects AllowedEffects { get; }

	/// <summary>The text of the drag preview.</summary>
	public string Label { get; }

	/// <summary>The paths of the files that the items stand for, which a drop outside the application receives.</summary>
	public IReadOnlyList<string> FilePaths { get; }

	/// <summary>
	/// The result of the drop, which completes after the target has done its work, possibly long after the operating system ended the drag.
	/// </summary>
	public Task<TransferResult> Completion => _completion.Task;

	/// <summary>Whether a tree of this process took the drop, so the end of the drag of the operating system does not decide how it ended.</summary>
	internal bool IsHandled { get; set; }

	// The source hears the result before the task completes, so a host that awaits the task finds the source's reaction done.
	internal void Complete(TransferResult result)
	{
		if (Interlocked.Exchange(ref _isCompleted, 1) != 0)
			return;

		_completed?.Invoke(this, result);
		_ = _completion.TrySetResult(result);
	}
}
