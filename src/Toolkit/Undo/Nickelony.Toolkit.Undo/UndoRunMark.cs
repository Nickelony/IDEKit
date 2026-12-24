namespace Nickelony.Toolkit.Undo;

/// <summary>Where a call stands in a run.</summary>
/// <param name="Run">The run that waits for the call.</param>
/// <param name="IsHostCall">
/// Whether the call comes from code of the host that the history called beside the entry, such as a handler. The run waits
/// for it all the same, and what it changes is a change of its own and no part of the entry.
/// </param>
internal sealed record UndoRunMark(UndoRun Run, bool IsHostCall = false);
