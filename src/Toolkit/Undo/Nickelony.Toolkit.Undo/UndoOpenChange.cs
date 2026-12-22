namespace Nickelony.Toolkit.Undo;

/// <summary>
/// A change in progress: a group or a capture that is open, which holds places until it ends.
/// </summary>
/// <param name="description">The text of the step that the change will make.</param>
/// <param name="author">Who makes the change, or <see langword="null"/> for the author that has no name.</param>
/// <param name="began">
/// The number of the moment at which a capture read the old state, or <see langword="null"/> for a group.
/// </param>
internal sealed class UndoOpenChange(string description, string? author, long? began = null)
{
	internal string Description { get; } = description;

	internal string? Author { get; } = author;

	internal long? Began { get; } = began;

	/// <summary>The places that the change was opened with, each in the history it counts for.</summary>
	internal List<(UndoStepList List, UndoPlaces Places)> Taken { get; } = [];

	/// <summary>What a group collected; a capture collects nothing.</summary>
	internal List<UndoChange> Changes { get; } = [];

	/// <summary>
	/// Why a change that the group collected left it, such as "a history was cleared", or <see langword="null"/> while the
	/// group holds everything it collected.
	/// </summary>
	/// <remarks>
	/// The document keeps what a dropped change did, so a revert of the group cannot take all of it back. The first cause
	/// stays.
	/// </remarks>
	internal string? DropCause { get; set; }

	/// <summary>
	/// Why a later change over the place of a capture stays in the document for good, so the capture leaves no step to undo,
	/// or <see langword="null"/> while none does.
	/// </summary>
	internal UndoLoss? CoveredBy { get; set; }

	/// <summary>Whether a revert took the changes of a group over and runs their entries.</summary>
	internal bool IsReverting { get; set; }

	/// <summary>
	/// Why the changes of a group leave once the revert in flight on them ended without running them, or
	/// <see langword="null"/> when nothing took one along.
	/// </summary>
	internal UndoLoss? TakenBy { get; set; }

	/// <summary>What the changes of a group touched together.</summary>
	internal UndoPlaces Places => UndoPlaces.Union([.. Changes.Select(change => change.Places)]);

	internal bool Holds(UndoStepList list, UndoPlaces places) =>
		Taken.Any(taken => taken.List == list && taken.Places.Overlaps(places))
		|| Changes.Any(change => change.IsOn(list) && change.Places.Overlaps(places));

	/// <summary>Shows what the change holds in a history as a step that is still in progress.</summary>
	internal UndoStep StepIn(UndoStepList list)
	{
		IEnumerable<UndoPlaces> held = Taken
			.Where(taken => taken.List == list)
			.Select(taken => taken.Places)
			.Concat(Changes.Where(change => change.IsOn(list)).Select(change => change.Places));

		return new UndoStep(list, node: null, Description, [Author], UndoPlaces.Union([.. held]));
	}

	/// <summary>Makes the step of the changes that a group holds.</summary>
	internal UndoNode ToNode() => new(Description, [Author], Changes, isGroup: true);
}
