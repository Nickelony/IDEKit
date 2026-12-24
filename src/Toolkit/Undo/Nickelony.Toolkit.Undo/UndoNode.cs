namespace Nickelony.Toolkit.Undo;

/// <summary>
/// What the lists hold for one step: its changes in the order they were made, shared by every history that it is on.
/// </summary>
internal sealed class UndoNode
{
	private readonly Dictionary<UndoStepList, UndoStep> _steps;
	private readonly Dictionary<UndoStepList, UndoPlaceIndex> _touched = [];

	/// <summary>Makes the step of a change that no group collected.</summary>
	internal UndoNode(UndoChange change)
		: this(change.Description, [change.Author], [change], isGroup: false) { }

	internal UndoNode(
		string description,
		IReadOnlyList<string?> authors,
		IEnumerable<UndoChange> changes,
		bool isGroup,
		IReadOnlyList<UndoBarrierDescriptor>? barriers = null
	)
	{
		Description = description;
		Authors = authors;
		IsGroup = isGroup;
		Barriers = barriers ?? [];

		Changes = [.. changes.OrderBy(change => change.First)];
		Last = Changes.Max(change => change.Last);
		Bytes = Changes.Sum(change => change.Bytes);

		_steps = Changes
			.SelectMany(change => change.Lists.Select(list => (List: list, change.Places)))
			.GroupBy(change => change.List, change => change.Places)
			.ToDictionary(
				places => places.Key,
				places => new UndoStep(places.Key, node: this, description, authors, UndoPlaces.Union([.. places])) { PartWithoutUndo = PartWithoutUndo }
			);

		Lists = [.. _steps.Keys.OrderBy(list => list.Sequence)];
	}

	internal string Description { get; private set; }

	internal IReadOnlyList<string?> Authors { get; }

	/// <summary>Whether the step keeps other entries out, as a group and a joined step do.</summary>
	internal bool IsGroup { get; }

	/// <summary>
	/// The changes without an undo that belong to the action of the step, which so takes back only a part of it: the barriers
	/// of its group, and the changes whose entries can never run again.
	/// </summary>
	internal IReadOnlyList<UndoBarrierDescriptor> Barriers { get; }

	/// <summary>The texts of <see cref="Barriers"/>, or <see langword="null"/> for none.</summary>
	internal string? PartWithoutUndo => Barriers.Count == 0 ? null : UndoStep.NameParts(Barriers.Select(barrier => barrier.Description));

	/// <summary>The changes of the step in the order they began.</summary>
	internal IReadOnlyList<UndoChange> Changes { get; }

	/// <summary>The lists that the step is on, in the order of their creation.</summary>
	internal UndoStepList[] Lists { get; }

	internal IReadOnlyList<UndoHistory> Histories => [.. Lists.Select(list => list.History)];

	internal long First => Changes[0].First;

	internal long Last { get; private set; }

	internal long Bytes { get; private set; }

	internal bool IsSpanning => Lists.Length > 1;

	/// <summary>Whether the changes of the step have a way back after an undo, as far as their order tells.</summary>
	/// <remarks>
	/// An entry that was recorded inside an open capture of the same place holds the state of a moment that the capture
	/// changed afterward. An undo still ends at the state in which the capture began, but nothing knows the way back.
	/// </remarks>
	internal bool HasWayBack
	{
		get
		{
			for (int index = 0; index < Changes.Count; index++)
			{
				UndoChange outer = Changes[index];

				// The changes are sorted by their begin, so only those right behind this one can have begun before it ended.
				for (int next = index + 1; next < Changes.Count && Changes[next].First < outer.Last; next++)
				{
					if (outer.IsCapture != Changes[next].IsCapture && Changes[next].LiesOver(outer))
						return false;
				}
			}

			return true;
		}
	}

	/// <summary>
	/// The history that forgot a step next to this one, whose entries do not look at what they would write over, or
	/// <see langword="null"/> for none.
	/// </summary>
	internal UndoHistory? ForgottenIn => Changes.Select(change => change.ForgottenIn).FirstOrDefault(list => list is not null)?.History;

	/// <summary>Whether the document holds the changes of the step.</summary>
	internal bool IsDone { get; set; } = true;

	/// <summary>Whether the lists hold the step, which is not so before it enters them and after it left.</summary>
	internal bool IsListed { get; set; }

	/// <summary>
	/// What was decided for the step while a run or a merge uses its entries, or <see langword="null"/> while neither does.
	/// </summary>
	internal UndoPin? Pin { get; set; }

	/// <summary>
	/// The number of the timeline at the last undo of the step when that was refused, or <see langword="null"/> when the last
	/// run ended in another way.
	/// </summary>
	internal long? RefusedAt { get; set; }

	/// <summary>Whether the last undo was refused and no newer change came to a history of the step since.</summary>
	internal bool WasRefused => RefusedAt is { } number && Array.TrueForAll(Lists, list => list.LastEntered <= number);

	/// <summary>Whether a run or a drop ended the merges into the step.</summary>
	internal bool IsSealed { get; set; }

	internal bool IsOn(UndoStepList list) => _steps.ContainsKey(list);

	/// <summary>The step as one of its histories shows it.</summary>
	internal UndoStep StepIn(UndoStepList list) => _steps[list];

	/// <summary>The step as a history shows it, or as another one of its histories does when this one shows none.</summary>
	internal UndoStep ShownNear(UndoStepList list) => StepIn(list.KeepsSteps ? list : Lists.FirstOrDefault(other => other.KeepsSteps) ?? list);

	/// <summary>Whether one author made the step alone or with others; every step answers an open question.</summary>
	internal bool IsBy(UndoAuthorKey? author) => author is not { } one || Authors.Contains(one.Name);

	/// <summary>
	/// Whether, in one history, a change of the step came later than a change of the other one and their places overlap.
	/// </summary>
	internal bool LiesOver(UndoNode other, UndoStepList list) =>
		Last > other.First && Overlaps(other, list) && (First > other.Last || TouchedIn(list).LiesOver(other.TouchedIn(list)));

	/// <summary>Whether the step lies over the other one in any history that holds both.</summary>
	internal bool LiesOver(UndoNode other)
	{
		foreach (UndoStepList list in Lists)
		{
			if (other.IsOn(list) && LiesOver(other, list))
				return true;
		}

		return false;
	}

	internal bool LiesOver(UndoChange change)
	{
		if (Last <= change.First)
			return false;

		foreach (UndoStepList list in change.Lists)
		{
			if (IsOn(list) && TouchedIn(list).HasAfter(change.Places, change.First))
				return true;
		}

		return false;
	}

	/// <summary>Whether a change of one history came later than a change of the step there and touched the same place.</summary>
	internal bool LiesUnder(UndoChange change, UndoStepList list) =>
		change.Last > First && change.IsOn(list) && IsOn(list) && TouchedIn(list).HasBefore(change.Places, change.Last);

	internal bool Overlaps(UndoNode other, UndoStepList list) => StepIn(list).Places.Overlaps(other.StepIn(list).Places);

	/// <summary>Takes in what an entry of the step was extended over.</summary>
	internal void Extend(UndoChange change, UndoPlaces places, long last, UndoEntryDescriptor descriptor)
	{
		change.Extend(places, last, descriptor);

		// A group keeps the name that it was opened with, whatever its last change became.
		if (!IsGroup)
			Description = descriptor.Description;

		Last = Math.Max(Last, last);
		Bytes = Changes.Sum(one => one.Bytes);

		foreach (UndoStepList list in change.Lists)
		{
			UndoStep step = StepIn(list);

			step.Description = Description;
			step.Places = UndoPlaces.Union([step.Places, places]);
			_ = _touched.Remove(list);
		}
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
			isGroup: true,
			[.. ordered.SelectMany(member => member.Barriers).Distinct()]
		);
	}

	/// <summary>Makes the part of the step that holds its changes of some of the lists.</summary>
	/// <remarks>A barrier of a history that the step has no change in belongs to each part.</remarks>
	internal UndoNode PartOn(IReadOnlyCollection<UndoStepList> lists) => new(
		Description,
		Authors,
		Changes.Where(change => change.Lists.Any(lists.Contains)),
		IsGroup,
		[.. Barriers.Where(barrier => lists.Contains(barrier.List) || !IsOn(barrier.List))]
	)
	{
		IsDone = IsDone,
	};

	/// <summary>Makes the part of the step that holds some of its changes.</summary>
	/// <returns>The part, or <see langword="null"/> when the step has none of these changes.</returns>
	internal UndoNode? PartOf(Func<UndoChange, bool> isIn)
	{
		UndoChange[] changes = [.. Changes.Where(isIn)];
		return changes.Length == 0 ? null : new UndoNode(Description, Authors, changes, IsGroup) { IsDone = IsDone };
	}

	/// <summary>Makes the step without changes whose entries can never run again.</summary>
	/// <remarks>
	/// Nothing takes back the done ones, as nothing takes back a barrier, so the step names them in the same way. The undone
	/// ones stay out of the document, where nothing is left to take back.
	/// </remarks>
	internal UndoNode Without(IReadOnlySet<UndoChange> gone) => new(
		Description,
		Authors,
		Changes.Where(change => !gone.Contains(change)),
		IsGroup,
		[
			.. Barriers,
			.. Changes
				.Where(change => IsDone && gone.Contains(change))
				.SelectMany(change => change.Lists, (change, list) => new UndoBarrierDescriptor(list, change.Description)),
		]
	)
	{
		IsDone = IsDone,
	};

	/// <summary>Makes the step whose parts were cut from it.</summary>
	internal static UndoNode Whole(IReadOnlyList<UndoNode> parts)
	{
		UndoNode first = parts[0];

		return new UndoNode(
			first.Description,
			first.Authors,
			parts.SelectMany(part => part.Changes),
			first.IsGroup,
			[.. parts.SelectMany(part => part.Barriers).Distinct()]
		)
		{
			IsDone = first.IsDone,
		};
	}

	/// <summary>
	/// Takes over the steps that hosts hold for another one, of which this is a part or which is a part of this.
	/// </summary>
	internal void Adopt(UndoNode other)
	{
		RefusedAt ??= other.RefusedAt;

		foreach (UndoStepList list in Lists.Where(other.IsOn))
		{
			UndoStep step = other.StepIn(list);

			step.Node = this;
			step.Places = StepIn(list).Places;
			step.PartWithoutUndo = PartWithoutUndo;

			_steps[list] = step;
		}
	}

	/// <summary>
	/// Lets go of the entries for the steps that hosts hold, once no list holds the step, because a host can keep a step for
	/// a journal as long as it likes.
	/// </summary>
	internal void Release()
	{
		foreach (UndoStep step in _steps.Values)
			step.Node = null;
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

	/// <summary>The places of the step in a history, which few steps are asked for.</summary>
	private UndoPlaceIndex TouchedIn(UndoStepList list)
	{
		if (!_touched.TryGetValue(list, out UndoPlaceIndex? touched))
			_touched.Add(list, touched = new UndoPlaceIndex(list, Changes.Where(change => change.IsOn(list))));

		return touched;
	}
}
