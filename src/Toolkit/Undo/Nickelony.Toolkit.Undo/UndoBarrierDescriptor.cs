namespace Nickelony.Toolkit.Undo;

/// <summary>
/// A change without an undo that belongs to a step, so the step is not the whole action: a barrier that the flow of its group
/// recorded, or a change whose entry can never run again.
/// </summary>
/// <param name="List">The history of the change.</param>
/// <param name="Description">What happened, such as "a permanent delete".</param>
internal sealed record UndoBarrierDescriptor(UndoStepList List, string Description);
