namespace Nickelony.Toolkit.Undo;

/// <summary>What an undo or a redo did.</summary>
/// <param name="Outcome">How it ended.</param>
/// <param name="Description">
/// The description of the entry that was applied, refused or dropped, or <see langword="null"/> when none was waiting.
/// </param>
/// <param name="Message">Why it did not apply, or <see langword="null"/>.</param>
public sealed record UndoResult(UndoOutcome Outcome, string? Description, string? Message)
{
	/// <summary>
	/// The author of the entry that was applied, refused or dropped, or <see langword="null"/> when the entry has none
	/// or none was waiting.
	/// </summary>
	/// <remarks>
	/// <see cref="IUndoEntry.Author"/> says what an author is and where the author of a step comes from.
	/// </remarks>
	public string? Author { get; init; }

	/// <summary>
	/// The first history with an entry above a spanning entry, when that is why the call was refused.
	/// </summary>
	public UndoHistory? BlockingHistory { get; init; }

	/// <summary>The description of the newest entry of <see cref="BlockingHistory"/>.</summary>
	public string? BlockingDescription { get; init; }

	/// <summary>
	/// The number of entries above the spanning entry in <see cref="BlockingHistory"/>, which the host undoes
	/// before it tries again.
	/// </summary>
	public int BlockingEntryCount { get; init; }

	/// <summary>The exception that ended the run, when the outcome is <see cref="UndoOutcome.Failed"/>.</summary>
	public Exception? Exception { get; init; }
}
