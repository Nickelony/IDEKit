using System.Collections.Immutable;

namespace Nickelony.Toolkit.Undo;

/// <summary>Why steps leave the lists for good.</summary>
/// <param name="Kind">What the event of the history reports.</param>
/// <param name="Cause">
/// The same as a clause, such as "a history was cleared", which completes the "because" of a group that lost a change.
/// </param>
internal sealed record UndoLoss(UndoDropKind Kind, string Cause)
{
	/// <summary>
	/// Whether the steps take only those along whose entries do not look at the document: a history forgot its own steps, or
	/// their entries can never run again.
	/// </summary>
	internal bool IsAlone { get; init; }

	/// <summary>
	/// Whether the loss is for the steps that something chose to end, and not for one that only goes along with them.
	/// </summary>
	internal bool IsOwn { get; init; } = true;

	/// <summary>
	/// Whether a run wrote over the changes, so the document holds neither them nor what was there before them.
	/// </summary>
	internal bool IsWrittenOver { get; init; }

	/// <summary>
	/// Whether a history forgot the changes because it shows another document from now on, so the document holds nothing of them.
	/// </summary>
	internal bool IsCleared { get; init; }

	/// <summary>Whether the document still holds the changes, which then leave something to repair.</summary>
	internal bool IsInDocument => !IsWrittenOver && !IsCleared;

	/// <summary>
	/// What each history in which the loss happened says where its list then ends, or <see langword="null"/> when it forgot
	/// its barriers there. A history that only shares a step with one of them is not here, because it says nothing.
	/// </summary>
	internal ImmutableDictionary<UndoStepList, string?> BarrierDescriptions { get; init; } = ImmutableDictionary<UndoStepList, string?>.Empty;

	/// <summary>Adds what some histories say where their lists then end.</summary>
	internal UndoLoss At(IEnumerable<UndoStepList> lists, string? description) =>
		this with { BarrierDescriptions = BarrierDescriptions.SetItems(lists.Select(list => KeyValuePair.Create(list, description))) };

	/// <summary>
	/// The loss of what this one ended already and a later one ends as well: it left for the first cause, and each history
	/// says what ended it last.
	/// </summary>
	internal UndoLoss Then(UndoLoss later) => this with { BarrierDescriptions = BarrierDescriptions.SetItems(later.BarrierDescriptions) };

	/// <summary>
	/// The loss for a change that goes along with the step. It ends whatever becomes of that change later, and it takes along
	/// what the change lies over, even when the step itself left alone. The document still holds that change, also where a
	/// run wrote over the step or a history forgot it.
	/// </summary>
	internal UndoLoss ForOthers() => this with { IsAlone = false, IsOwn = false, IsWrittenOver = false, IsCleared = false };

	/// <summary>
	/// What the event reports for one of the steps. An undone one that only goes along with an obsolete one answered nothing
	/// itself, so what it lost is its redo.
	/// </summary>
	internal UndoDropKind KindFor(UndoNode step) =>
		Kind == UndoDropKind.Obsolete && !IsOwn && !step.IsDone ? UndoDropKind.RedoEnded : Kind;

	/// <summary>The loss without the histories that it holds, for a message that is given once they can be gone.</summary>
	internal UndoLoss WithoutHistories() => this with { BarrierDescriptions = ImmutableDictionary<UndoStepList, string?>.Empty };

	/// <summary>The loss of changes whose entries answered that they can never run again.</summary>
	internal static UndoLoss OfGone(IEnumerable<UndoChange> gone) =>
		new(UndoDropKind.Obsolete, $"nothing undoes {UndoStep.NameParts(gone.Select(change => change.Description))}") { IsAlone = true };

	/// <summary>Says that an undo took back everything but the part that was lost.</summary>
	internal string ExplainIncomplete(string description) =>
		$"Part of \"{description}\" could not be taken back, because {Cause}"
			+ (
				Kind == UndoDropKind.Obsolete && IsOwn ? ". "
				: IsWrittenOver ? ", which wrote over that part. "
				: IsCleared ? ", which forgot that part. "
				: ", so the document still holds that part. "
			)
			+ "The rest was taken back.";
}
