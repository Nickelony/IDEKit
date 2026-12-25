namespace Nickelony.Toolkit.Undo;

/// <summary>A change that its entry takes in at this moment, which adds nothing to the lists.</summary>
/// <remarks>
/// The entry is code of the host, so it is extended outside the lock. Until then, the step is pinned, and the places are held
/// by a change in progress, which every other call sees.
/// </remarks>
/// <param name="Change">The change whose entry continues.</param>
/// <param name="Last">The number of what the entry takes in.</param>
/// <param name="Step">The step that ends with the entry, or <see langword="null"/> for a change of an open group.</param>
/// <param name="Group">The group that held the change, or <see langword="null"/> for none.</param>
/// <param name="Open">The change in progress.</param>
internal sealed record UndoAmendment(UndoChange Change, long Last, UndoNode? Step, UndoOpenChange? Group, UndoOpenChange Open);
