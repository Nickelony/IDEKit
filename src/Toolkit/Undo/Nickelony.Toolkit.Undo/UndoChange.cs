namespace Nickelony.Toolkit.Undo;

/// <summary>One change that histories received: its entry, the places it touched and when it was made.</summary>
/// <remarks>
/// <para>
/// A change has the number of its record. One that took time has two: <see cref="First"/> is when it began and
/// <see cref="Last"/> when it ended, as for a capture and for a drag whose entries merged. Another change between the two
/// came both earlier and later, so neither can be undone without the other.
/// </para>
/// <para>
/// The constructor reads what the rules need from the entry, which is code of the host, so it runs outside the lock of the
/// tracker and before the change gets its number.
/// </para>
/// </remarks>
internal sealed class UndoChange
{
	// One TiB, far beyond what an entry can hold, so no sum over the steps of a history leaves the range of a long.
	private const long MaxBytes = 1L << 40;

	private readonly bool _checksContent;

	/// <param name="entry">The entry of the change.</param>
	/// <param name="lists">The lists of every history that the change touched.</param>
	/// <param name="reportFault">
	/// Receives the exception of a size that could not be estimated, which then counts as nothing.
	/// </param>
	internal UndoChange(IUndoEntry entry, UndoStepList[] lists, Action<Exception> reportFault)
	{
		Entry = entry;
		Lists = lists;

		Description = entry.Description;
		Author = string.IsNullOrWhiteSpace(entry.Author) ? null : entry.Author;

		// A record is never refused, so an entry of code without nullable annotations that names no places changes everything.
		Places = entry.Places ?? UndoPlaces.Everything;
		Bytes = EstimateBytes(entry, fallback: 0, reportFault);
		_checksContent = entry.ChecksContent;
	}

	internal IUndoEntry Entry { get; }

	/// <summary>The text that the entry had when the history last read it.</summary>
	internal string Description { get; private set; }

	/// <summary>Who made the change, where a blank name says no more than none.</summary>
	internal string? Author { get; }

	/// <summary>The lists that the change is on: one for a plain entry, several for a spanning one.</summary>
	internal UndoStepList[] Lists { get; set; }

	internal UndoPlaces Places { get; set; }

	/// <summary>What the entry said that it holds when the history last read it.</summary>
	internal long Bytes { get; private set; }

	/// <summary>Whether a capture made the change, whose entry knows only the states at its begin and at its end.</summary>
	internal bool IsCapture { get; init; }

	/// <summary>
	/// Whether the change can become one step with another one, as a plain record of one history does and an entry that the
	/// host recorded over a set of histories does not.
	/// </summary>
	internal bool CanMerge { get; init; }

	/// <summary>
	/// Whether a later change of the same place left its history and stays in the document for good, so the entry of this one
	/// can cover no more.
	/// </summary>
	internal bool IsCovered { get; set; }

	/// <summary>
	/// The histories in which an entry worked at the places when the change was recorded. Nothing tells whether the entry
	/// wrote before or after the change, so nothing tells what the document held before it.
	/// </summary>
	internal IReadOnlyCollection<UndoStepList> BlindIn { get; private set; } = [];

	/// <summary>
	/// The histories whose document may hold something else at the places than what the change wrote, although no step lies
	/// over it, until an undo of it writes a known state there.
	/// </summary>
	internal IReadOnlyCollection<UndoStepList> UnsureIn { get; private set; } = [];

	/// <summary>
	/// The history that forgot a step over the change, or under it while it was undone, when the entry would write over what
	/// is there without a look; <see langword="null"/> while the entry may run.
	/// </summary>
	internal UndoStepList? ForgottenIn { get; private set; }

	/// <summary>
	/// Whether the entry answered that it can never run again, because something outside the history ended what it did.
	/// </summary>
	internal bool IsObsolete { get; set; }

	/// <summary>
	/// Whether code of the host extends the entry at this moment. An entry that leaves meanwhile is disposed after that.
	/// </summary>
	internal bool IsExtending { get; set; }

	/// <summary>Whether the entry left while the host extended it, so it is still to be disposed.</summary>
	internal bool OwesDisposal { get; set; }

	internal long First { get; set; }

	internal long Last { get; set; }

	/// <summary>The dispatcher of the first history that has one, for an entry that names none.</summary>
	internal IUiDispatcher? FallbackDispatcher => Lists.Select(list => list.Options.Dispatcher).FirstOrDefault(dispatcher => dispatcher is not null);

	/// <summary>Makes the change of a barrier, which no entry can take back.</summary>
	internal static UndoChange CreateBarrier(UndoStepList list, UndoPlaces places, string description, long number)
	{
		return new UndoChange(UndoEntryFactory.CreateWithoutRedo(description, static () => { }), [list], static _ => { })
		{
			Places = places,
			First = number,
			Last = number,
		};
	}

	/// <summary>
	/// Asks an entry for its size, brings a value that no entry can have into range, and keeps the known one when it throws.
	/// </summary>
	internal static long EstimateBytes(IUndoEntry entry, long fallback, Action<Exception> reportFault) =>
		CallbackContainment.RunOrDefault(() => Math.Clamp(entry.EstimatedBytes, 0, MaxBytes), fallback, reportFault);

	/// <summary>
	/// Asks the entry whether it can be done again. One that cannot answer has no way back that anybody could rely on.
	/// </summary>
	internal bool CanRedo(Action<Exception> reportFault) => CallbackContainment.RunOrDefault(() => Entry.CanRedo, fallbackValue: false, reportFault);

	/// <summary>Notes that an entry worked at the places in a history when the change was recorded.</summary>
	internal void BlindTo(UndoStepList list) => BlindIn = [.. BlindIn, list];

	/// <summary>Notes that some histories may hold something else at the places of the change than what it wrote.</summary>
	internal void DoubtIn(IEnumerable<UndoStepList> lists) => UnsureIn = [.. UnsureIn.Union(lists)];

	/// <summary>Notes that a history forgot a step that the change lies next to.</summary>
	/// <returns>Whether that keeps the entry from running, which it could do before.</returns>
	internal bool ForgetIn(UndoStepList list)
	{
		if (_checksContent || ForgottenIn is not null)
			return false;

		ForgottenIn = list;
		return true;
	}

	/// <summary>Notes that the entry of the change wrote its places in a history.</summary>
	/// <returns>Whether nothing told what the document held before that, or nothing tells what it holds now.</returns>
	internal bool Settle(UndoStepList list)
	{
		bool isUnknown = UnsureIn.Contains(list) || BlindIn.Contains(list);
		UnsureIn = [.. UnsureIn.Where(other => other != list)];

		return isUnknown;
	}

	internal bool IsOn(UndoStepList list) => Array.IndexOf(Lists, list) >= 0;

	/// <summary>Takes in a later change that the entry stands for as well.</summary>
	internal void Extend(UndoPlaces places, long last, UndoEntryDescriptor descriptor)
	{
		Places = places;
		Last = last;
		(Description, Bytes) = descriptor;
	}

	/// <summary>Whether the change touched one of some places in a history.</summary>
	internal bool Touches(UndoPlaces places, UndoStepList list)
	{
		list.Questions++;
		return IsOn(list) && Places.Overlaps(places);
	}

	/// <summary>Whether the change came later than another one that touched the same place in the same history.</summary>
	internal bool LiesOver(UndoChange other)
	{
		other.Lists[0].Questions++;
		return Last > other.First && Lists.Any(other.IsOn) && Places.Overlaps(other.Places);
	}

	/// <summary>Whether the entry changes every place that another change touched.</summary>
	internal bool Covers(UndoChange other) => other.Lists.All(IsOn) && Places.Covers(other.Places);
}
