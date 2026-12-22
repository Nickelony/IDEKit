namespace Nickelony.Toolkit.Undo;

/// <summary>Why steps leave the lists for good.</summary>
/// <param name="Kind">What the event of the history reports.</param>
/// <param name="Cause">
/// The same as a clause, such as "a history was cleared", which completes the "because" of a group that lost a change.
/// </param>
internal readonly record struct UndoLoss(UndoDropKind Kind, string Cause);
