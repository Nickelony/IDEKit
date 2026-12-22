namespace Nickelony.Toolkit.Undo.Commands;

/// <summary>The answer of the undo and redo commands: how the run ended and which step it concerned.</summary>
/// <param name="Outcome">
/// How the run ended: applied, refused or nothing to apply; a canceled and a failed run end the command instead.
/// </param>
/// <param name="Description">
/// The description of the step that was applied or refused, or <see langword="null"/> when none waited.
/// </param>
/// <param name="Message">
/// Why the run did not apply, such as the file that changed since, or <see langword="null"/>.
/// </param>
public sealed record UndoCommandResult(UndoOutcome Outcome, string? Description, string? Message)
{
	/// <summary>
	/// The author of the step that was applied or refused, or <see langword="null"/> when the step has none or none
	/// waited.
	/// </summary>
	/// <remarks>
	/// <see cref="IUndoEntry.Author"/> says what an author is.
	/// </remarks>
	public string? Author { get; init; }

	/// <summary>
	/// The description of the newest step above a refused one that spans several histories, or <see langword="null"/>.
	/// </summary>
	public string? BlockingDescription { get; init; }

	/// <summary>The number of steps above a refused step that spans several histories, or zero.</summary>
	public int BlockingEntryCount { get; init; }
}
