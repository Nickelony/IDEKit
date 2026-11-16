namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// What a target answers at the moment of a drop: the effect for the operating system now, and the work that follows.
/// </summary>
/// <param name="Effect">
/// The single effect to hand back to the operating system; <see cref="TransferEffects.None"/> when the drop is refused.
/// </param>
/// <param name="Completion">
/// The task of the work behind an accepted drop, which completes with what it did, possibly seconds later.
/// </param>
public sealed record DropResult(TransferEffects Effect, Task<TransferResult> Completion);
