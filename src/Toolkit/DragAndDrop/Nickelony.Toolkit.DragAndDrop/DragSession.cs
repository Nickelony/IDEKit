namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// One drag of items out of a source, with the typed items that any target of the hub can read at the drop.
/// </summary>
public sealed class DragSession
{
	private readonly TaskCompletionSource<TransferResult> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly Action<DragSession, TransferResult>? _completed;

	private int _isCompleted;

	internal DragSession(
		Guid sourceId,
		string sourceKind,
		Type itemType,
		IReadOnlyList<object> items,
		IReadOnlyList<object> keys,
		TransferEffects allowedEffects,
		string label,
		IReadOnlyList<string> filePaths,
		object? origin,
		Action<DragSession, TransferResult>? completed,
		IReadOnlyList<int>? sourceIndexes = null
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
		Origin = origin;
		SourceIndexes = sourceIndexes;

		_completed = completed;
	}

	/// <summary>The id of the session, which the descriptor in the data of the operating system carries.</summary>
	public Guid SessionId { get; } = Guid.NewGuid();

	/// <summary>The id of the source that started the drag.</summary>
	public Guid SourceId { get; }

	/// <summary>
	/// The host's name for the kind of items the source holds, which a target reads to decide whether it accepts them.
	/// </summary>
	public string SourceKind { get; }

	/// <summary>The type of the items.</summary>
	public Type ItemType { get; }

	/// <summary>The dragged items in visual order, without an item whose ancestor is dragged too.</summary>
	public IReadOnlyList<object> Items { get; }

	/// <summary>The keys of <see cref="Items"/>; a source without keys uses the items themselves.</summary>
	public IReadOnlyList<object> Keys { get; }

	/// <summary>What the source lets a target do with the items.</summary>
	public TransferEffects AllowedEffects { get; }

	/// <summary>The text of the drag preview.</summary>
	public string Label { get; }

	/// <summary>
	/// The paths of the files that the items stand for, which a drop outside the application receives.
	/// </summary>
	public IReadOnlyList<string> FilePaths { get; }

	/// <summary>
	/// The collection or the container the items were dragged out of, or <see langword="null"/> when the source
	/// names none.
	/// </summary>
	/// <remarks>
	/// A target that moves the items out of their list removes them from the origin once they arrived.
	/// A move that another application reports removes nothing, because the origin is known in this process only.
	/// </remarks>
	public object? Origin { get; }

	/// <summary>
	/// The indexes of <see cref="Items"/> in <see cref="Origin"/>, in the order of <see cref="Items"/>,
	/// or <see langword="null"/> when the source does not know them.
	/// </summary>
	/// <remarks>
	/// A target that reorders or moves out of a list reads the places from here, because two items of a list
	/// can be equal and a search by value finds the first of them. A target uses them only while the origin still holds
	/// each item at its index, which for an item of a reference type means the same instance.
	/// </remarks>
	public IReadOnlyList<int>? SourceIndexes { get; }

	/// <summary>
	/// The result of the drop, which completes after the target has done its work, possibly long after the operating
	/// system ended the drag.
	/// </summary>
	public Task<TransferResult> Completion => _completion.Task;

	/// <summary>
	/// Whether a target of this process took the drop, so the end of the drag of the operating system does not decide
	/// how it ended.
	/// </summary>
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
