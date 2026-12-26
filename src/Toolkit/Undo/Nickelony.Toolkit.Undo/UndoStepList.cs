namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The list of one history: its done steps in the order of their changes, its undone steps in the order they were undone,
/// and what the file holds.
/// </summary>
/// <remarks>
/// It keeps the order and answers what is on it. Which step may run, join or leave is a question over several histories,
/// so <see cref="UndoTimeline"/> owns the rules. The caller holds the lock of the tracker.
/// </remarks>
internal sealed class UndoStepList(UndoHistoryOptions options, long sequence, UndoHistory? history = null)
{
	private readonly List<UndoNode> _done = [];
	private readonly List<UndoNode> _undone = [];

	// The changes that the document and the file do not agree on: done after the save, or saved as done and undone since.
	private readonly HashSet<UndoChange> _unsaved = [];

	private readonly Dictionary<UndoAuthorKey, int> _depths = [];

	private bool _isSavedStateLost;
	private string? _barrierDescription;

	internal UndoHistoryOptions Options { get; } = options;

	/// <summary>The largest number of done steps of each author, which starts as the options say.</summary>
	internal int MaxDepth { get; set; } = options.MaxDepth;

	/// <summary>The place of the history in the order of the creation, which also orders the histories of a step.</summary>
	internal long Sequence { get; } = sequence;

	internal UndoHistory History => history ?? throw new InvalidOperationException("The list belongs to no history.");

	internal bool IsRemoved { get; set; }

	/// <summary>The done steps, sorted by their last change.</summary>
	internal IReadOnlyList<UndoNode> Done => _done;

	/// <summary>The undone steps, with the one that was undone last at the end.</summary>
	internal IReadOnlyList<UndoNode> Undone => _undone;

	/// <summary>The authors who made a done step.</summary>
	internal IReadOnlyCollection<UndoAuthorKey> Authors => _depths.Keys;

	/// <summary>What the done and the undone steps hold together, as their entries estimate it.</summary>
	internal long Bytes { get; private set; }

	/// <summary>
	/// Whether the lists are away from the saved point. <see cref="UndoTimeline.IsDirty"/> also knows what runs.
	/// </summary>
	internal bool IsDirty => PendingSave is not null || _isSavedStateLost || _unsaved.Count > 0;

	/// <summary>The save that is in progress, or <see langword="null"/> for none.</summary>
	internal UndoSaveState? PendingSave { get; set; }

	/// <summary>Counts how often a rule asked whether something lies over a change of the history.</summary>
	/// <remarks>
	/// A rule that walks over the whole history or the whole group for each entry still answers right, and only this number
	/// shows it, so a test reads it.
	/// </remarks>
	internal long Questions { get; set; }

	/// <summary>The number of the last clear, so a call that waits finds out that the document is another one.</summary>
	internal long ClearedAt { get; set; }

	/// <summary>
	/// Whether a step came, grew or lost its depth since the list was last brought to its limits, for which older steps make
	/// room.
	/// </summary>
	/// <remarks>
	/// An undo and a redo only move a step that the list holds already, so no limit takes a step for them, least of all the
	/// one that they moved.
	/// </remarks>
	internal bool OwesRoom { get; set; }

	/// <summary>Counts what happened to the steps, so the result of a run can tell that something came after it.</summary>
	internal long StepChanges { get; set; }

	/// <summary>Counts what changed the document, so a save sees that something came while the host read it.</summary>
	internal long Revision { get; private set; }

	/// <summary>
	/// The number of the last change around which the document may hold something else than what the lists describe, although
	/// no step says so.
	/// </summary>
	/// <remarks>
	/// The undo or the redo of a change that began before writes over that, so the file can hold what the document held there
	/// before. A save does not end the doubt, because the file then holds that very state. The number knows no places, so the
	/// history can have unsaved changes although the document equals the file, which asks the user once too often and loses
	/// nothing.
	/// </remarks>
	internal long UnsureUntil { get; private set; }

	/// <summary>The text of the barrier that bounds an empty undo list; a removed history has none.</summary>
	internal string? BarrierDescription
	{
		get => !IsRemoved && _done.Count == 0 ? _barrierDescription : null;
		set => _barrierDescription = value;
	}

	/// <summary>Puts a step on the list, where an undone one counts as undone last.</summary>
	internal void Add(UndoNode node)
	{
		if (node.IsDone)
			Insert(node);
		else
			_undone.Add(node);

		Bytes += node.Bytes;
	}

	/// <summary>Takes a step off the list.</summary>
	internal void Remove(UndoNode node)
	{
		if (!TakeDone(node))
			_ = _undone.Remove(node);

		Bytes -= node.Bytes;
	}

	/// <summary>Moves a step that ran to the steps of its new state.</summary>
	internal void Move(UndoNode node)
	{
		if (node.IsDone)
		{
			_ = _undone.Remove(node);
			Insert(node);
		}
		else
		{
			_ = TakeDone(node);
			_undone.Add(node);
		}
	}

	/// <summary>
	/// Chooses the step that an undo or a redo runs when the call hands none over, which is the first one of
	/// <see cref="List"/>.
	/// </summary>
	internal UndoNode? Choose(bool redo, UndoAuthorKey? author) => List(redo, author).FirstOrDefault();

	/// <summary>Lists the steps in the order in which repeated undo calls, or redo calls, take them.</summary>
	/// <remarks>
	/// The list of an author is that of the history without the steps of the others. The order comes first, because a step of
	/// an author can wait for another one of the same author by way of a step of somebody else.
	/// </remarks>
	/// <param name="redo"><see langword="true"/> for the redo; <see langword="false"/> for the undo.</param>
	/// <param name="author">
	/// The author whose steps the call asks for, or <see langword="null"/> for the steps of all.
	/// </param>
	internal IEnumerable<UndoNode> List(bool redo, UndoAuthorKey? author)
	{
		// Nobody walks a long list for an author who has no step on it.
		if (!redo && author is { } one && DepthOf(one) == 0)
			return [];

		return (redo ? _undone.AsEnumerable().Reverse() : ListDone(_done.Count)).Where(node => node.IsBy(author));
	}

	/// <summary>The done steps and the undone steps whose last change came after a number.</summary>
	internal IEnumerable<UndoNode> Since(long number) => DoneSince(number).Concat(_undone.Where(undone => undone.Last > number));

	/// <summary>The done steps whose last change came after a number, the newest first.</summary>
	internal IEnumerable<UndoNode> DoneSince(long number)
	{
		for (int index = _done.Count - 1; index >= 0 && _done[index].Last > number; index--)
			yield return _done[index];
	}

	/// <summary>
	/// Finds the oldest step of an author who has too many, or the oldest step of all beyond the byte budget, as long as the
	/// newest steps stay without it.
	/// </summary>
	/// <remarks>
	/// The oldest done step is the one that repeated undo calls come to last, so it lies over none that it would take along.
	/// The newest steps are the one that an undo takes next and the one that changed last, of the history and, for the depth,
	/// of the author. They are two only where a long group ended under later steps. For the budget, an undone step can be the
	/// one that changed last. When several authors have too many, the newest of their oldest steps leaves first, because it
	/// can be a step of them all.
	/// </remarks>
	/// <param name="openGroups">The open groups, through which a step can take another one along.</param>
	/// <returns>
	/// The step that leaves next, or <see langword="null"/> while the list keeps to its options and while the oldest step
	/// would take one of the newest along.
	/// </returns>
	internal UndoNode? FindStepBeyondLimits(IEnumerable<UndoOpenChange> openGroups)
	{
		UndoNode[] beyondDepth =
		[
			.. Authors.Where(author => DepthOf(author) > MaxDepth).Select(author => FindOldest(author, openGroups)).OfType<UndoNode>().Distinct(),
		];

		return beyondDepth.Length switch
		{
			0 => Bytes > Options.MaxEstimatedBytes ? FindOldest(openGroups) : null,
			1 => beyondDepth[0],
			_ => List(redo: false, author: null).First(beyondDepth.Contains),
		};
	}

	/// <summary>Finds the done step that the undo calls of an author come to last, or those without an author.</summary>
	/// <returns>
	/// The last one of <see cref="List"/>, or <see langword="null"/> when there is none or a step in use ties the oldest ones
	/// together.
	/// </returns>
	internal UndoNode? FindLastToUndo(UndoAuthorKey? author)
	{
		int end = _done.FindIndex(node => node.IsBy(author));

		if (end < 0)
			return null;

		// All steps that began after the first ones ended come before them, so nobody walks a long list for its end.
		while (_done.FindLastIndex(node => node.First <= _done[end].Last) is int reached && reached > end)
			end = reached;

		return ListDone(end + 1).LastOrDefault(node => node.IsBy(author));
	}

	/// <summary>Ends the merges into the done steps, so the next entry starts a step of its own.</summary>
	/// <param name="authors">The authors whose steps take in nothing more, or <see langword="null"/> for those of all.</param>
	internal void Seal(IReadOnlyList<string?>? authors = null)
	{
		foreach (UndoNode node in _done.Where(node => authors is null || node.Authors.Any(authors.Contains)))
			node.IsSealed = true;
	}

	/// <summary>The number of done steps that an author made, alone or with others.</summary>
	internal int DepthOf(UndoAuthorKey author) => _depths.GetValueOrDefault(author);

	/// <summary>Notes that the document took in a change, or that a run turned one from done to undone or back.</summary>
	internal void Turn(UndoChange change)
	{
		Revision++;

		if (!_unsaved.Remove(change))
			_ = _unsaved.Add(change);
	}

	/// <summary>Notes that a change stays as it is for good, which loses the file when the file holds it otherwise.</summary>
	internal void Leave(UndoChange change)
	{
		if (_unsaved.Remove(change))
			_isSavedStateLost = true;
	}

	/// <summary>
	/// Notes that nothing tells what the document holds around the changes up to a number, as <see cref="UnsureUntil"/> says.
	/// </summary>
	internal void MarkUnsure(long until) => UnsureUntil = Math.Max(UnsureUntil, until);

	/// <summary>
	/// Whether the last save found the change as it is now, so its entry takes in nothing more. A save that failed or
	/// lost its point counts, so what one undo takes back does not depend on what became of the file.
	/// </summary>
	internal bool IsSaved(UndoChange change) => !_unsaved.Contains(change);

	/// <summary>Notes that a change became one with an older one, which every save finds in the same state.</summary>
	internal void Fold(UndoChange newer) => _ = _unsaved.Remove(newer);

	/// <summary>Notes that the file holds the document as it is now.</summary>
	/// <param name="isExact">
	/// Whether the steps of the list describe the document, which they do not while something is half done.
	/// </param>
	internal void Save(bool isExact)
	{
		_unsaved.Clear();
		_isSavedStateLost = !isExact;
	}

	internal void LoseSavedState()
	{
		Revision++;
		_isSavedStateLost = true;
	}

	/// <summary>
	/// Notes that the document changed while the same changes are done, so what a save has read until now can be gone.
	/// </summary>
	internal void Touch() => Revision++;

	/// <summary>Puts an extended step in its new place and counts its bytes again.</summary>
	internal void Update(UndoNode node, long bytesBefore)
	{
		_ = TakeDone(node);
		Insert(node);
		Bytes += node.Bytes - bytesBefore;
	}

	/// <summary>Finds the oldest done step of an author, unless one of the newest steps would leave with it.</summary>
	private UndoNode? FindOldest(UndoAuthorKey author, IEnumerable<UndoOpenChange> openGroups) =>
		FindLastToUndo(author) is { } oldest
		&& IsApart(oldest, [.. ListNewest(author: null), .. ListNewest(author)], openGroups)
			? oldest
			: null;

	/// <summary>Finds the oldest step of all, done or undone, unless one of the newest steps would leave with it.</summary>
	private UndoNode? FindOldest(IEnumerable<UndoOpenChange> openGroups) =>
		_undone.Append(FindLastToUndo(author: null)).OfType<UndoNode>().MinBy(node => node.Last) is { } oldest
		&& IsApart(oldest, [.. ListNewest(author: null), _done.TakeLast(1).Concat(_undone).MaxBy(node => node.Last)], openGroups)
			? oldest
			: null;

	/// <summary>Lists the done step that an undo takes next and the one that changed last.</summary>
	private IEnumerable<UndoNode?> ListNewest(UndoAuthorKey? author) => [Choose(redo: false, author), _done.FindLast(node => node.IsBy(author))];

	/// <summary>Whether a step is none of the newest ones and takes none of them along when it leaves.</summary>
	private static bool IsApart(UndoNode oldest, UndoNode?[] newest, IEnumerable<UndoOpenChange> openGroups) =>
		newest.OfType<UndoNode>().Distinct().All(node => node != oldest && !UndoStepWalker.FindHolders(node, openGroups).Contains(oldest));

	private void Insert(UndoNode node)
	{
		int index = _done.Count;

		while (index > 0 && _done[index - 1].Last > node.Last)
			index--;

		_done.Insert(index, node);
		Count(node, 1);
	}

	private bool TakeDone(UndoNode node)
	{
		if (!_done.Remove(node))
			return false;

		Count(node, -1);
		return true;
	}

	private void Count(UndoNode node, int steps)
	{
		foreach (string? author in node.Authors)
		{
			UndoAuthorKey key = new(author);
			int depth = DepthOf(key) + steps;

			if (depth > 0)
				_depths[key] = depth;
			else
				_ = _depths.Remove(key);
		}
	}

	/// <summary>
	/// Lists the done steps in the order of repeated undo calls: always the newest one that none of the rest lies over.
	/// </summary>
	/// <remarks>
	/// Only a step that took time, such as a group, can wait for one before it in the list. Two steps that lie over each other
	/// while one is in use are left out, because neither can be undone alone.
	/// </remarks>
	/// <param name="count">How many of the first steps of the list count, which none of the others may lie under.</param>
	private IEnumerable<UndoNode> ListDone(int count)
	{
		// Each step that waits, the newest first, with one that lies over it, so nobody asks again before that one passed.
		List<(UndoNode Step, UndoNode? Over)> waiting = [];

		for (int index = count - 1; index >= 0; index--)
		{
			waiting.Add((_done[index], FindOver(_done[index], index, waiting)));

			while (waiting.FindIndex(one => one.Over is null) is >= 0 and int free)
			{
				UndoNode passed = waiting[free].Step;
				waiting.RemoveAt(free);

				yield return passed;

				for (int other = 0; other < waiting.Count; other++)
				{
					if (waiting[other].Over == passed)
						waiting[other] = (waiting[other].Step, FindOver(waiting[other].Step, index, waiting));
				}
			}
		}
	}

	/// <summary>Finds a step that lies over another one, among those that wait and those before an index.</summary>
	private UndoNode? FindOver(UndoNode step, int end, List<(UndoNode Step, UndoNode? Over)> waiting)
	{
		foreach ((UndoNode other, _) in waiting)
		{
			if (other != step && other.LiesOver(step))
				return other;
		}

		// The steps are sorted by their last change, so only the last ones can lie over this one.
		for (int index = end - 1; index >= 0 && _done[index].Last > step.First; index--)
		{
			if (_done[index].LiesOver(step))
				return _done[index];
		}

		return null;
	}
}
