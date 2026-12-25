namespace Nickelony.Toolkit.Undo.Commands;

/// <summary>The answer of the undo and redo commands: how the run ended and which step it concerned.</summary>
/// <param name="Outcome">
/// How the run ended: applied, incomplete, refused or nothing to apply; a canceled and a failed run end the command
/// instead.
/// </param>
/// <param name="Description">
/// The description of the step that was applied or refused, or <see langword="null"/> when none waited.
/// </param>
/// <param name="Message">
/// Why the run did not apply, such as the file that changed since, or which part of the step has no undo, or
/// <see langword="null"/>.
/// </param>
public sealed record UndoCommandResult(UndoOutcome Outcome, string? Description, string? Message)
{
	/// <summary>
	/// Who made the step that was applied or refused, as <see cref="UndoStep.Authors"/> describes; empty when none waited.
	/// </summary>
	public IReadOnlyList<string?> Authors { get; init; } = [];

	/// <summary>
	/// The description of the step or of the change in progress that lies in the way of a refused step, or
	/// <see langword="null"/> when nothing does.
	/// </summary>
	public string? BlockingDescription { get; init; }

	/// <summary>
	/// Who makes or made what <see cref="BlockingDescription"/> names, as <see cref="UndoStep.Authors"/> describes; empty
	/// when nothing lies in the way.
	/// </summary>
	public IReadOnlyList<string?> BlockingAuthors { get; init; } = [];

	/// <summary>
	/// The places of what <see cref="BlockingDescription"/> names, with a comma between them or <c>Everything</c>, or
	/// <see langword="null"/> when nothing lies in the way.
	/// </summary>
	public string? BlockingPlaces { get; init; }

	/// <summary>
	/// Whether what <see cref="BlockingDescription"/> names is still going on, so the same command can succeed once it
	/// ended. A finished step in the way has to be undone or redone first instead.
	/// </summary>
	public bool IsBlockingInProgress { get; init; }

	/// <summary>
	/// Whether the same command is refused as long as the step is on the list, as <see cref="UndoResult.IsPermanent"/>
	/// describes, so nobody tries it again. The message says so as well.
	/// </summary>
	public bool IsPermanent { get; init; }
}
