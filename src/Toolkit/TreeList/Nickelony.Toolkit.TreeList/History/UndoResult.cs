namespace Nickelony.Toolkit.TreeList;

/// <summary>What an undo or a redo did.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Label">The label of the entry that was applied or dropped, or <see langword="null"/> when none was waiting.</param>
/// <param name="Message">Why it did not apply, or <see langword="null"/>.</param>
public sealed record UndoResult(UndoOutcome Outcome, string? Label, string? Message);
