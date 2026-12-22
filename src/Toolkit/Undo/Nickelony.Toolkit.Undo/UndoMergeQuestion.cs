namespace Nickelony.Toolkit.Undo;

/// <summary>
/// A record that could become one with the newest step of its author, which only the entry of that step can decide.
/// </summary>
/// <remarks>
/// The entry is code of the host, so the tracker asks it outside the lock. Until the answer, the step is pinned and the
/// record is a change in progress, which every other call sees.
/// </remarks>
/// <param name="Step">The step that would take the change in.</param>
/// <param name="Newer">The change of the record.</param>
/// <param name="Places">What the step would touch with it.</param>
/// <param name="Open">The record as a change in progress.</param>
internal sealed record UndoMergeQuestion(UndoNode Step, UndoChange Newer, UndoPlaces Places, UndoOpenChange Open)
{
	internal UndoChange Older => Step.Changes[0];
}
