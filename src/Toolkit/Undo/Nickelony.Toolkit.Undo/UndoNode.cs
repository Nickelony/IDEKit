namespace Nickelony.Toolkit.Undo;

/// <summary>
/// What the lists hold for one step: its changes in the order they were made, shared by every history that it is on.
/// </summary>
internal sealed class UndoNode
{
	private readonly Dictionary<UndoStepList, UndoStep> _steps;

	internal UndoNode(string description, IReadOnlyList<string?> authors, IEnumerable<UndoChange> changes, bool isGroup)
	{
		Description = description;
		Authors = authors;
		IsGroup = isGroup;

		Changes = [.. changes.OrderBy(change => change.First)];
		Last = Changes.Max(change => change.Last);
		Bytes = Changes.Sum(change => change.Entry.EstimatedBytes);

		_steps = Changes
			.SelectMany(change => change.Lists.Select(list => (List: list, change.Places)))
			.GroupBy(change => change.List, change => change.Places)
			.ToDictionary(
				places => places.Key,
				places => new UndoStep(places.Key, node: this, description, authors, UndoPlaces.Union([.. places]))
			);

		Lists = [.. _steps.Keys.OrderBy(list => list.Sequence)];
	}

	internal string Description { get; }

	internal IReadOnlyList<string?> Authors { get; }

	/// <summary>Whether the step keeps other entries out, as a group and a joined step do.</summary>
	internal bool IsGroup { get; }

	/// <summary>The changes of the step in the order they began.</summary>
	internal IReadOnlyList<UndoChange> Changes { get; }

	/// <summary>The lists that the step is on, in the order of their creation.</summary>
	internal UndoStepList[] Lists { get; }

	internal IReadOnlyList<UndoHistory> Histories => [.. Lists.Select(list => list.History)];

	internal long First => Changes[0].First;

	internal long Last { get; private set; }

	internal long Bytes { get; private set; }

	internal bool IsSpanning => Lists.Length > 1;

	/// <summary>Whether the step can be done again after an undo.</summary>
	/// <remarks>
	/// An entry that was recorded inside an open capture of the same place holds the state of a moment that the capture
	/// changed afterward. An undo still ends at the state in which the capture began, but nothing knows the way back.
	/// </remarks>
	internal bool CanRedo =>
		Changes.All(change => change.Entry.CanRedo)
		&& !Changes.Where(change => change.IsCapture).Any(capture => Changes.Any(inner => !inner.IsCapture && inner.LiesOver(capture) && capture.LiesOver(inner)));

	/// <summary>Whether the document holds the changes of the step.</summary>
	internal bool IsDone { get; set; } = true;

	/// <summary>Whether the lists hold the step, which is not so before it enters them and after it left.</summary>
	internal bool IsListed { get; set; }

	/// <summary>Whether the lists held the step before it left them.</summary>
	internal bool WasListed { get; set; }

	/// <summary>
	/// Why the step leaves once the run in flight on it ended, or <see langword="null"/> when nothing took it along.
	/// </summary>
	internal UndoLoss? TakenBy { get; set; }

	/// <summary>Whether a run or a drop ended the merges into the step.</summary>
	internal bool IsSealed { get; set; }

	/// <summary>The step as one of its histories shows it.</summary>
	internal UndoStep StepIn(UndoStepList list) => _steps[list];

	/// <summary>Whether one author made the step alone or with others; every step answers an open question.</summary>
	internal bool IsBy(UndoAuthorKey? author) => author is not { } one || Authors.Contains(one.Name);

	/// <summary>
	/// Whether, in one history, a change of the step came later than a change of the other one and their places overlap.
	/// </summary>
	internal bool LiesOver(UndoNode other, UndoStepList list)
	{
		if (Last <= other.First || !Overlaps(other, list))
			return false;

		return First > other.Last
			|| Changes.Where(change => change.IsOn(list)).Any(change => other.Changes.Any(below => below.IsOn(list) && change.LiesOver(below)));
	}

	/// <summary>Whether the step lies over the other one in any history that holds both.</summary>
	internal bool LiesOver(UndoNode other) => Last > other.First && Lists.Any(list => other._steps.ContainsKey(list) && LiesOver(other, list));

	internal bool LiesOver(UndoChange change) => Last > change.First && Changes.Any(above => above.LiesOver(change));

	internal bool Overlaps(UndoNode other, UndoStepList list) => StepIn(list).Places.Overlaps(other.StepIn(list).Places);

	/// <summary>Takes in what an entry of the step was extended over.</summary>
	internal void Extend(UndoChange change, UndoPlaces places, long last)
	{
		change.Places = places;
		change.Last = last;

		Last = Math.Max(Last, last);
		Bytes = Changes.Sum(one => one.Entry.EstimatedBytes);

		foreach (UndoStepList list in change.Lists)
			StepIn(list).Places = UndoPlaces.Union([StepIn(list).Places, places]);
	}

	/// <summary>
	/// Makes one step of steps that cannot be undone without each other, which names all of their authors.
	/// </summary>
	internal static UndoNode Join(IEnumerable<UndoNode> members)
	{
		UndoNode[] ordered = [.. members.OrderBy(member => member.First)];

		return new UndoNode(
			string.Join(", ", ordered.Select(member => member.Description).Distinct()),
			[.. ordered.SelectMany(member => member.Authors).Distinct()],
			ordered.SelectMany(member => member.Changes),
			isGroup: true
		);
	}

	/// <summary>Makes the part of the step that holds its changes of some of the lists.</summary>
	internal UndoNode PartOn(IReadOnlyCollection<UndoStepList> lists)
	{
		return new UndoNode(Description, Authors, Changes.Where(change => change.Lists.Any(lists.Contains)), IsGroup)
		{
			IsDone = IsDone,
			IsListed = IsListed,
			TakenBy = TakenBy,
		};
	}

	/// <summary>Takes over the steps that hosts hold for the whole of which this is a part.</summary>
	internal void Replace(UndoNode whole)
	{
		foreach (UndoStepList list in Lists)
		{
			_steps[list] = whole.StepIn(list);
			_steps[list].Node = this;
		}
	}

	/// <summary>
	/// Splits the lists of the step into the sets that its changes tie together: a change on several lists keeps them in
	/// one set.
	/// </summary>
	/// <returns>The sets, each in the order of the creation, and the sets in the order of their first list.</returns>
	internal List<UndoStepList[]> Partition()
	{
		List<HashSet<UndoStepList>> sets = [.. Lists.Select(list => new HashSet<UndoStepList> { list })];

		foreach (UndoChange change in Changes.Where(change => change.Lists.Length > 1))
		{
			HashSet<UndoStepList>[] tied = [.. sets.Where(set => set.Overlaps(change.Lists))];

			_ = sets.RemoveAll(tied.Contains);
			sets.Add([.. tied.SelectMany(set => set)]);
		}

		return [.. sets.Select(set => set.OrderBy(list => list.Sequence).ToArray()).OrderBy(set => set[0].Sequence)];
	}
}
