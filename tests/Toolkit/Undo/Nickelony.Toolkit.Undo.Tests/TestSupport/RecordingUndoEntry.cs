namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// An entry that writes each call to a log that a test shares among entries, and answers as the test scripts it.
/// </summary>
/// <remarks>
/// The log lines read <c>check-undo name</c>, <c>undo name</c>, <c>check-redo name</c>,
/// <c>redo name</c> and <c>dispose name</c>, so a test reads the order of the calls of several entries from one list.
/// A merge absorbs the newer entry when <see cref="MergesWith"/> accepts it.
/// </remarks>
internal sealed class RecordingUndoEntry(string description, List<string>? log = null) : IUndoEntry, IDisposable
{
	/// <summary>The log of the test, or a log of this entry alone.</summary>
	public List<string> Log { get; } = log ?? [];

	public string Description { get; set; } = description;

	public string? Author { get; init; }

	public UndoPlaces Places { get; init; } = UndoPlaces.Everything;

	public IUiDispatcher? Dispatcher { get; init; }

	public bool CanRedo { get; init; } = true;

	public bool ChecksContent { get; init; }

	public long EstimatedBytes { get; set; }

	/// <summary>The answer of the next undo check.</summary>
	public UndoReadiness UndoReadiness { get; set; } = UndoReadiness.Ready;

	/// <summary>The answer of the next redo check.</summary>
	public UndoReadiness RedoReadiness { get; set; } = UndoReadiness.Ready;

	/// <summary>The exception that the undo throws after it logged, or <see langword="null"/>.</summary>
	public Exception? UndoFailure { get; set; }

	/// <summary>The exception that the redo throws after it logged, or <see langword="null"/>.</summary>
	public Exception? RedoFailure { get; set; }

	/// <summary>The exception that each check throws, or <see langword="null"/>.</summary>
	public Exception? CheckFailure { get; set; }

	/// <summary>
	/// The answer of the undo check that the test makes the check await, which replaces <see cref="UndoReadiness"/>, or
	/// <see langword="null"/>.
	/// </summary>
	public Func<Task<UndoReadiness>>? UndoCheck { get; init; }

	/// <summary>Decides whether the entry absorbs a newer one, or <see langword="null"/> to never merge.</summary>
	public Func<IUndoEntry, bool>? MergesWith { get; init; }

	/// <summary>
	/// An action that the undo runs after it logged, such as a recorder call that belongs to the playback.
	/// </summary>
	public Action? OnUndo { get; set; }

	/// <summary>The thread that ran the last call.</summary>
	public int LastThreadId { get; private set; }

	/// <summary>The thread of every call, in the order of the calls, with the name that the log line carries.</summary>
	public List<(string Call, int ThreadId)> Calls { get; } = [];

	/// <summary>Whether the token of the last undo or redo was canceled when the call began.</summary>
	public bool SawCancellation { get; private set; }

	public int DisposeCount { get; private set; }

	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken)
	{
		Note("check-undo");

		if (CheckFailure is { } failure)
			throw failure;

		return UndoCheck is { } check ? new ValueTask<UndoReadiness>(check()) : new ValueTask<UndoReadiness>(UndoReadiness);
	}

	public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken)
	{
		Note("check-redo");

		if (CheckFailure is { } failure)
			throw failure;

		return new ValueTask<UndoReadiness>(RedoReadiness);
	}

	public ValueTask UndoAsync(CancellationToken cancellationToken)
	{
		Note("undo");
		SawCancellation = cancellationToken.IsCancellationRequested;

		OnUndo?.Invoke();
		return UndoFailure is { } failure ? throw failure : ValueTask.CompletedTask;
	}

	public ValueTask RedoAsync(CancellationToken cancellationToken)
	{
		Note("redo");
		SawCancellation = cancellationToken.IsCancellationRequested;

		return RedoFailure is { } failure ? throw failure : ValueTask.CompletedTask;
	}

	public bool TryMerge(IUndoEntry newer) => MergesWith?.Invoke(newer) ?? false;

	public void Dispose()
	{
		DisposeCount++;
		Note("dispose");
	}

	private void Note(string call)
	{
		LastThreadId = Environment.CurrentManagedThreadId;

		Calls.Add((call, LastThreadId));
		Log.Add($"{call} {Description}");
	}
}
