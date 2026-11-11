namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>An undo entry that records its calls and can refuse or fail on a test's behalf.</summary>
internal sealed class RecordingUndoEntry(string label) : IUndoEntry
{
	public string Label { get; } = label;

	public string? Refusal { get; init; }

	public Exception? Failure { get; init; }

	public List<string> Calls { get; } = [];

	public bool CanUndo(out string? reason)
	{
		reason = Refusal;
		return Refusal is null;
	}

	public Task UndoAsync(CancellationToken cancellationToken)
	{
		Calls.Add($"undo {Label}");
		return Failure is null ? Task.CompletedTask : Task.FromException(Failure);
	}

	public Task RedoAsync(CancellationToken cancellationToken)
	{
		Calls.Add($"redo {Label}");
		return Task.CompletedTask;
	}
}
