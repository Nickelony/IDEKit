namespace Nickelony.Toolkit.Undo;

/// <summary>The entry that <see cref="UndoEntryFactory"/> builds from delegates.</summary>
internal sealed class UndoDelegateEntry(string description, Func<CancellationToken, ValueTask> undoAsync, Func<CancellationToken, ValueTask>? redoAsync)
	: IUndoEntry
{
	public string Description => description;

	public string? Author { get; init; }

	public UndoPlaces Places { get; init; } = UndoPlaces.Everything;

	public bool CanRedo => redoAsync is not null;

	public long EstimatedBytes { get; init; }

	// A check of one direction says nothing about the other one.
	public bool ChecksContent => CheckUndo is not null && (CheckRedo is not null || !CanRedo);

	internal Func<UndoReadiness>? CheckUndo { get; init; }

	internal Func<UndoReadiness>? CheckRedo { get; init; }

	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => new(CheckUndo?.Invoke() ?? UndoReadiness.Ready);

	public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => new(CheckRedo?.Invoke() ?? UndoReadiness.Ready);

	public ValueTask UndoAsync(CancellationToken cancellationToken) => undoAsync(cancellationToken);

	public ValueTask RedoAsync(CancellationToken cancellationToken) =>
		redoAsync?.Invoke(cancellationToken) ?? throw new InvalidOperationException($"'{description}' cannot be done again.");
}
