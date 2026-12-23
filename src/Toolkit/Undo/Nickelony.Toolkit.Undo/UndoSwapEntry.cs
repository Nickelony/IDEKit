namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The entry of a capture: it swaps the held state with the state of the object, in either direction.
/// </summary>
internal sealed class UndoSwapEntry<TState>(UndoCaptureRequest<TState> request, TState held) : IUndoEntry
{
	private TState _held = held;

	public string Description => request.Description;

	public string? Author => request.Author;

	public UndoPlaces Places => request.Places;

	public IUiDispatcher? Dispatcher => request.Dispatcher;

	public long EstimatedBytes => request.EstimateBytes?.Invoke(_held) ?? 0;

	private object? MergeKey => request.MergeKey;

	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => new(Check());

	public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => new(Check());

	public ValueTask UndoAsync(CancellationToken cancellationToken)
	{
		Swap();
		return ValueTask.CompletedTask;
	}

	public ValueTask RedoAsync(CancellationToken cancellationToken)
	{
		Swap();
		return ValueTask.CompletedTask;
	}

	// The entry reads and applies the state of its own request, so it stands for a newer change only where its places hold that change.
	public bool TryMerge(IUndoEntry newer) =>
		MergeKey is { } key
		&& newer is UndoSwapEntry<TState> { MergeKey: { } otherKey } other
		&& Places.Covers(other.Places)
		&& key.Equals(otherKey);

	private UndoReadiness Check() => request.CheckState?.Invoke(_held) ?? UndoReadiness.Ready;

	private void Swap()
	{
		TState now = request.CaptureState();

		request.ApplyState(_held);
		_held = now;
	}
}
