namespace Nickelony.Toolkit.Undo;

/// <summary>A change without an undo that the flow of a group recorded, so the step of the group is not the whole action.</summary>
/// <param name="List">The history of the barrier.</param>
/// <param name="Description">What happened, such as "a permanent delete".</param>
internal sealed record UndoBarrierDescriptor(UndoStepList List, string Description);
