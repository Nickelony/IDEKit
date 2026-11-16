namespace Nickelony.Toolkit.Undo;

/// <summary>The entry that <see cref="UndoEntryFactory"/> builds from delegates.</summary>
internal sealed class UndoDelegateEntry(string description, Func<CancellationToken, ValueTask> undo, Func<CancellationToken, ValueTask>? redo)
	: IUndoEntry
{
	public string Description => description;

	public bool CanRedo => redo is not null;

	public ValueTask UndoAsync(CancellationToken cancellationToken) => undo(cancellationToken);

	public ValueTask RedoAsync(CancellationToken cancellationToken) =>
		redo?.Invoke(cancellationToken) ?? throw new InvalidOperationException($"'{description}' cannot be done again.");
}
