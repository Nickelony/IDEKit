namespace Nickelony.Toolkit.Undo;

/// <summary>One change that histories received: its entry, the places it touched and when it was made.</summary>
/// <remarks>
/// A change has the number of its record. One that took time has two: <see cref="First"/> is when it began and
/// <see cref="Last"/> when it ended, as for a capture and for a drag whose entries merged. Another change between the two
/// came both earlier and later, so neither can be undone without the other.
/// </remarks>
internal sealed class UndoChange(IUndoEntry entry, UndoStepList[] lists, UndoPlaces places, long first, long last)
{
	internal IUndoEntry Entry { get; } = entry;

	/// <summary>The lists that the change is on: one for a plain entry, several for a spanning one.</summary>
	internal UndoStepList[] Lists { get; } = lists;

	internal UndoPlaces Places { get; set; } = places;

	/// <summary>Whether a capture made the change, whose entry knows only the states at its begin and at its end.</summary>
	internal bool IsCapture { get; init; }

	/// <summary>
	/// Whether the change can become one step with another one, as a plain record of one history does and an entry that the
	/// host recorded over a set of histories does not.
	/// </summary>
	internal bool CanMerge { get; init; }

	internal long First { get; } = first;

	internal long Last { get; set; } = last;

	/// <summary>The dispatcher of the first history that has one, for an entry that names none.</summary>
	internal IUiDispatcher? FallbackDispatcher => Lists.Select(list => list.Options.Dispatcher).FirstOrDefault(dispatcher => dispatcher is not null);

	/// <summary>
	/// The change on the lists that take steps, or <see langword="null"/> when none does, as after the removal of its
	/// history.
	/// </summary>
	internal UndoChange? WhereTaken()
	{
		if (Lists.All(list => list.TakesSteps))
			return this;

		UndoStepList[] taking = [.. Lists.Where(list => list.TakesSteps)];
		return taking.Length > 0
			? new UndoChange(Entry, taking, Places, First, Last) { IsCapture = IsCapture, CanMerge = CanMerge }
			: null;
	}

	internal bool IsOn(UndoStepList list) => Array.IndexOf(Lists, list) >= 0;

	/// <summary>Whether the change came later than another one that touched the same place in the same history.</summary>
	internal bool LiesOver(UndoChange other) => Last > other.First && Lists.Any(other.IsOn) && Places.Overlaps(other.Places);
}
