namespace Nickelony.Toolkit.Undo;

/// <summary>What an undo or a redo did.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Description">
/// The description of the step that was applied, refused or dropped, or <see langword="null"/> when none was waiting or
/// the call was canceled before it chose one, as it does once no other run is in its way.
/// </param>
/// <param name="Message">Why it did not apply, or <see langword="null"/>.</param>
public sealed record UndoResult(UndoOutcome Outcome, string? Description, string? Message)
{
	/// <summary>
	/// The step that was applied, refused or dropped, as the history that received the call shows it, or
	/// <see langword="null"/> where <see cref="Description"/> is.
	/// </summary>
	/// <remarks>
	/// The revert of a group answers none, because what an open group holds is no step of a history yet.
	/// </remarks>
	public UndoStep? Step { get; init; }

	/// <summary>
	/// The step or the change in progress that has to go first, when something in the way of <see cref="Step"/> is why the
	/// call was refused.
	/// </summary>
	/// <remarks>
	/// Nothing lies in the way of this step itself, so <see cref="UndoStep.History"/> can run it at once when its author
	/// agrees, and a host that hands over what each refusal names always comes to <see cref="Step"/>.
	/// <see cref="UndoStep.IsInProgress"/> tells the change that only its own end takes out of the way.
	/// </remarks>
	public UndoStep? BlockingStep { get; init; }

	/// <summary>
	/// Whether the same call is refused as long as the step is on the list, so a host offers another way and an agent does not
	/// try again.
	/// </summary>
	/// <remarks>
	/// <para>
	/// It is so when <see cref="Step"/>, or <see cref="BlockingStep"/> in its way, lies under a change that no step describes
	/// any more, as <see cref="UndoStep.IsPermanentlyRefused"/> tells. <see cref="UndoHistory.UndoHereOnlyAsync"/> can still
	/// undo the part of it in another history, and <see cref="UndoHistory.Discard"/> gives it up.
	/// </para>
	/// <para>
	/// It is so too for a call that asks for what the step does not allow: one author for a step of several, which an undo for
	/// all authors runs, and <see cref="UndoHistory.UndoHereOnlyAsync"/> for one change across several histories. Every other
	/// refusal can pass, or make way for the one that stays. An obsolete step has left the list, so the next call takes
	/// another one.
	/// </para>
	/// </remarks>
	public bool IsPermanent { get; init; }

	/// <summary>The exception that ended the run, when the outcome is <see cref="UndoOutcome.Failed"/>.</summary>
	public Exception? Exception { get; init; }

	/// <summary>Makes the result of a run that left a part of the step as it was.</summary>
	/// <param name="message">Which part, before what the entries said about it.</param>
	internal UndoResult ToIncomplete(string message) =>
		this with { Outcome = UndoOutcome.Incomplete, Message = Message is { } why ? $"{message} {why}" : message };

	/// <summary>
	/// Adds a sentence to the message, which can be the reason of a host that does not end as a sentence.
	/// </summary>
	internal string? MessageWith(string? further) =>
		Message is not { Length: > 0 } message ? further
		: message[^1] is '.' or '!' or '?' or '…' or '。' ? $"{message} {further}"
		: $"{message}. {further}";
}
