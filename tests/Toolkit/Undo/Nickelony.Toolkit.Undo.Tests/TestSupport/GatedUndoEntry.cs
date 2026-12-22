namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// An entry whose undo and redo wait at a gate that the test opens, so a test holds a run in flight while it acts.
/// </summary>
internal sealed class GatedUndoEntry(string description) : IUndoEntry
{
	private readonly TaskCompletionSource _undoStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource _undoGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource _redoStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource _redoGate = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public string Description { get; } = description;

	public string? Author { get; init; }

	public UndoPlaces Places { get; init; } = UndoPlaces.Everything;

	/// <summary>Completes when the undo began and waits at its gate.</summary>
	public Task UndoStarted => _undoStarted.Task;

	/// <summary>Completes when the redo began and waits at its gate.</summary>
	public Task RedoStarted => _redoStarted.Task;

	public void ReleaseUndo() => _undoGate.TrySetResult();

	public void ReleaseRedo() => _redoGate.TrySetResult();

	public async ValueTask UndoAsync(CancellationToken cancellationToken)
	{
		_undoStarted.TrySetResult();
		await _undoGate.Task.ConfigureAwait(false);
	}

	public async ValueTask RedoAsync(CancellationToken cancellationToken)
	{
		_redoStarted.TrySetResult();
		await _redoGate.Task.ConfigureAwait(false);
	}
}
