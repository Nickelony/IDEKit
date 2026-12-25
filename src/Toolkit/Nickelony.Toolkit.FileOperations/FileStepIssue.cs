namespace Nickelony.Toolkit.FileOperations;

/// <summary>One reason why a step of an undo or a redo cannot run.</summary>
/// <param name="Readiness">What the history is told.</param>
/// <param name="Path">The file or folder in the way, or the one that is missing.</param>
/// <param name="State">The state of the file in the way, so the same file with a newer text is another issue.</param>
internal sealed record FileStepIssue(UndoReadiness Readiness, string Path, FileState State = default);
