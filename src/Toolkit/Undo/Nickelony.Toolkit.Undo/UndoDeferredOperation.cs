namespace Nickelony.Toolkit.Undo;

/// <summary>A change of the lists that waits for the runs on the histories it touches to end.</summary>
internal sealed class UndoDeferredOperation(IReadOnlyList<UndoHistory> histories, Action<UndoChangeSet> apply)
{
	internal IReadOnlyList<UndoHistory> Histories { get; } = histories;
	internal void Apply(UndoChangeSet changes) => apply(changes);
}
