namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// A gate for <see cref="RecordingUndoEntry.UndoCheck"/>, so a run stays in flight on a recorded entry while a test acts.
/// </summary>
internal sealed class GatedUndoCheck
{
	private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource<UndoReadiness> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Completes when the check began and waits at the gate.</summary>
	public Task Started => _started.Task;

	public Task<UndoReadiness> CheckAsync()
	{
		_ = _started.TrySetResult();
		return _answer.Task;
	}

	/// <summary>Opens the gate with the answer of the check, which is ready when the test names none.</summary>
	public void Release(UndoReadiness? answer = null) => _answer.SetResult(answer ?? UndoReadiness.Ready);
}
