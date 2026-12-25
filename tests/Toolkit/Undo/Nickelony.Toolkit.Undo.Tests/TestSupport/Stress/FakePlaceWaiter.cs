namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>Waits for a place as a host does, which asks again whenever a history says that it has changed.</summary>
internal sealed class FakePlaceWaiter : IDisposable
{
	private readonly UndoHistory _history;
	private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Listens from here on, so no change between a question and the wait after it is missed.</summary>
	/// <param name="history">The history whose place the host asks for.</param>
	public FakePlaceWaiter(UndoHistory history)
	{
		_history = history;
		_history.Changed += OnChanged;
	}

	/// <summary>Waits for a change since the last wait, or since the waiter listens.</summary>
	public async Task WaitForChangeAsync()
	{
		await Volatile.Read(ref _changed).Task;
		Volatile.Write(ref _changed, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
	}

	public void Dispose() => _history.Changed -= OnChanged;

	private void OnChanged(object? sender, EventArgs e) => _ = Volatile.Read(ref _changed).TrySetResult();
}
