namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Runs one undo or redo of a history: it takes the lanes, checks the entry, runs it and moves it to the opposite list;
/// or it reverts the entries of a group that no list holds yet.
/// </summary>
/// <remarks>
/// <para>
/// The run holds one lane for each history of the entry, taken in the order of the creation sequence numbers,
/// so two runs over the same histories cannot wait for each other. It confirms that the entry is the newest
/// of each history before it checks anything, and it marks every history as running so that a record from outside waits
/// until the run ends.
/// </para>
/// <para>
/// The run marks its async flow, so a recorder in that flow knows that a change belongs to the running entry.
/// The same mark tells a call that an entry, a check or a handler makes from inside the run that the run, or a run that
/// this run started inside of, holds the lane of its history, or of a history that the next entry of the call spans, so
/// the call is refused instead of waiting for a run that waits for it.
/// An entry that fails after it changed state, a check that throws, and a child that throws after an earlier child
/// changed state each end the run as a failure with a barrier.
/// </para>
/// </remarks>
internal sealed class UndoRunner(
	UndoTracker tracker,
	UndoHistory history,
	bool redo,
	bool hereOnly,
	string? author,
	UndoChangeSet changes,
	UndoRunner? outer
)
{
	// What a call made from inside a run is told, because the call would wait for the lane of the run that waits for it.
	internal const string ReentryMessage =
		"An undo or a redo cannot start from inside a run that holds the history: it would wait for that run to end.";

	private readonly List<UndoHistory> _held = [];

	// The run whose flow started this one, which keeps its histories until this run ends.
	private readonly UndoRunner? _outer = outer;

	private UndoHistory[] _busy = [];
	private UndoNode? _node;
	private IUndoEntry? _currentEntry;
	private bool _isEnded;

	internal IUndoEntry? CurrentEntry => Volatile.Read(ref _currentEntry);

	/// <summary>Whether the run ended, after which a flow that inherited its marker no longer belongs to it.</summary>
	internal bool IsEnded => Volatile.Read(ref _isEnded);

	internal void Enter(IUndoEntry entry) => Volatile.Write(ref _currentEntry, entry);

	/// <summary>Returns this run while it lasts, otherwise the first run that started it and has not ended.</summary>
	/// <remarks>
	/// A flow that an ended run left behind carries the marker of that run, and the run that this method finds
	/// is the outer run of a call from it.
	/// </remarks>
	internal UndoRunner? FirstLiveRun()
	{
		for (UndoRunner? run = this; run is not null; run = run._outer)
		{
			if (!run.IsEnded)
				return run;
		}

		return null;
	}

	/// <summary>
	/// Whether this run, or a run that it started inside of, keeps a history busy, which is when a call for that
	/// history from the flow of this run would wait for the lane that the run holds.
	/// </summary>
	internal bool Holds(UndoHistory candidate)
	{
		lock (tracker.Gate)
		{
			for (UndoRunner? run = this; run is not null; run = run._outer)
			{
				if (run._busy.Contains(candidate))
					return true;
			}
		}

		return false;
	}

	internal async ValueTask<UndoResult> RunAsync(CancellationToken cancellationToken)
	{
		// The flow of a run that holds the history is the flow of its entries, so the call would wait for the lane of a run that waits for it.
		if (_outer?.Holds(history) == true)
			return Reentry();

		tracker.MarkRun(this);

		try
		{
			cancellationToken.ThrowIfCancellationRequested();

			(UndoNode? node, UndoResult? early) = await AcquireAsync(cancellationToken).ConfigureAwait(true);

			if (node is null)
				return early ?? new UndoResult(UndoOutcome.NothingToApply, Description: null, Message: null);

			if (early is not null)
				return early;

			UndoReadiness? known = null;

			if (hereOnly && node.IsSpanning)
			{
				(UndoNode? own, UndoResult? refusal, known) = await CutAsync(node, cancellationToken).ConfigureAwait(true);

				if (refusal is not null)
					return refusal;

				node = own ?? throw new InvalidOperationException("The cut of the step gave neither a part nor a refusal.");
			}

			_node = node;
			Enter(node.Entry);

			return await RunNodeAsync(node, known, cancellationToken).ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return Canceled(_node);
		}
		finally
		{
			End();
		}
	}

	/// <summary>
	/// Undoes the entries of a group that a revert closed, which no list holds yet, as one group, while the run holds
	/// every history they touch.
	/// </summary>
	/// <param name="group">The group, which keeps collecting until the run holds the histories.</param>
	/// <param name="histories">
	/// The histories the entries touched when the group closed, in the order of the creation sequence numbers.
	/// </param>
	/// <returns>
	/// What the revert did, and the entry that ran, which the caller disposes once the lists changed; the entry is
	/// <see langword="null"/> when none ran or a barrier or a clear dropped them all.
	/// </returns>
	/// <remarks>
	/// <para>
	/// The caller creates the run with the first of <paramref name="histories"/>, which this path does not read. The
	/// lanes are taken in order, so the revert cannot wait for a run that waits for it, and the entries run without a
	/// token, because a group half reverted is worse than one reverted.
	/// </para>
	/// <para>
	/// A barrier or a clear can drop entries of the group until the run holds the histories, and nothing changes them after
	/// that. A revert that runs the rest answers <see cref="UndoOutcome.Incomplete"/>, because the document keeps what the
	/// dropped entries did. A refusal commits the group through the tracker, which waits for this run to end, so a barrier or
	/// a clear that lands before the commit still drops entries.
	/// </para>
	/// </remarks>
	internal async ValueTask<(UndoResult Result, UndoGroupEntry? Reverted)> RevertAsync(UndoGroup group, UndoHistory[] histories)
	{
		if (_outer is { } outer && histories.Any(outer.Holds))
			return (tracker.KeepGroup(group, histories, UndoOutcome.Refused, ReentryMessage), null);

		tracker.MarkRun(this);

		// The histories that the entries of the group touch, which a barrier narrows until the run holds them.
		UndoHistory[] reached = histories;

		try
		{
			foreach (UndoHistory spanned in histories)
			{
				await spanned.Lane.WaitAsync(CancellationToken.None).ConfigureAwait(true);
				_held.Add(spanned);
			}

			(UndoHistory[] Histories, IUndoEntry Entry)[] children;
			bool moved;

			lock (tracker.Gate)
			{
				_busy = histories;

				foreach (UndoHistory busy in _busy)
					busy.RunCount++;

				// The run holds the histories from here on, so the entries of the group stay as they are, a step that another flow committed
				// after the group began shows in the revision, and a change that waits for another run would land over the revert.
				children = [.. group.Children];
				reached = [.. children.SelectMany(child => child.Histories).Distinct().OrderBy(history => history.Sequence)];

				moved =
					tracker.HasDeferredLocked(reached)
					|| group.StartRevisions.Any(start => start.Key.CurrentRevision != start.Value);

				if (children.Length == 0)
					tracker.DetachGroupLocked(group);
			}

			// The group had entries when it closed, so only a barrier or a clear emptied it, and the document keeps what they did.
			if (children.Length == 0)
				return (group.Incomplete(anyTakenBack: false), null);

			if (moved)
			{
				string message =
					$"Another change reached the history after \"{group.Description}\" began, so taking it back would undo over that change. "
					+ "Nothing was taken back, and the group commits as its disposal would.";

				return (tracker.KeepGroup(group, reached, UndoOutcome.Refused, message), null);
			}

			UndoGroupEntry entry = new(tracker, group.Description, group.Author, children);

			Enter(entry);

			UndoReadiness readiness = await UndoEntryInvoker
				.CheckAsync(tracker, entry, redo: false, fallback: null, CancellationToken.None)
				.ConfigureAwait(true);

			if (readiness.Kind != UndoReadinessKind.Ready)
				return (tracker.KeepGroup(group, reached, UndoOutcome.Refused, readiness.Reason), null);

			await UndoEntryInvoker.RunAsync(tracker, entry, redo: false, fallback: null, CancellationToken.None).ConfigureAwait(true);

			lock (tracker.Gate)
			{
				tracker.DetachGroupLocked(group);

				// The file holds what the entries did, so no revision names its state any more. The point is forgotten while the run
				// holds the histories, so a save that waits for the run to end stays.
				foreach (UndoHistory saved in group.SavedWhileCollecting)
					saved.ForgetSavedLocked(changes);
			}

			UndoResult result = group.DropCause is null
				? new UndoResult(UndoOutcome.Applied, group.Description, Message: null) { Author = group.Author }
				: group.Incomplete(anyTakenBack: true);

			return (result, entry);
		}
		catch (UndoRefusedException refused)
		{
			// An entry that refuses before any child of the group changed state leaves the group whole, as a refused undo does.
			return (tracker.KeepGroup(group, reached, UndoOutcome.Refused, refused.Readiness.Reason), null);
		}
		catch (Exception exception)
		{
			// The check or an entry threw, so the state the entries left cannot be trusted, as after a failed undo. The group still
			// collects, so the barrier drops and disposes its entries as it does those of an open group.
			string description = $"the failed revert of \"{group.Description}\"";

			lock (tracker.Gate)
			{
				foreach (UndoHistory spanned in reached)
					spanned.BarrierLocked(description, changes);

				tracker.DetachGroupLocked(group);
			}

			return (new UndoResult(UndoOutcome.Failed, group.Description, exception.Message) { Author = group.Author, Exception = exception }, null);
		}
		finally
		{
			End();
		}
	}

	private async ValueTask<(UndoNode? Node, UndoResult? Early)> AcquireAsync(CancellationToken cancellationToken)
	{
		while (true)
		{
			await history.Lane.WaitAsync(cancellationToken).ConfigureAwait(true);
			_held.Add(history);

			UndoNode? node;
			UndoResult? early = null;

			lock (tracker.Gate)
			{
				node = history.NewestLocked(redo);

				// The author is read under the lock that a record takes, and the run holds the history from here on,
				// so no step of another author can slip above the one that was checked.
				if (node is null)
					early = NothingToApplyLocked();
				else if (author is not null && !string.Equals(node.Author, author, StringComparison.Ordinal))
					early = NotByAuthor(node, author);
				else if (!node.IsSpanning)
					BeginLocked(node);
			}

			if (node is null || early is not null || !node.IsSpanning)
				return (node, early);

			// The lanes of a spanning entry are taken in the order of the sequence numbers, so the lane of this history goes first back.
			ReleaseLanes();

			// An entry that covers a history of a run of this flow would wait for the lane of that run, which waits for this call.
			if (_outer is { } outer && node.Histories.Any(outer.Holds))
				return (node, Reentry());

			foreach (UndoHistory spanned in node.Histories)
			{
				await spanned.Lane.WaitAsync(cancellationToken).ConfigureAwait(true);
				_held.Add(spanned);
			}

			lock (tracker.Gate)
			{
				if (!node.IsRemoved && ReferenceEquals(history.NewestLocked(redo), node))
				{
					early = hereOnly ? null : BlockingLocked(node);

					if (early is null)
						BeginLocked(node);

					return (node, early);
				}
			}

			ReleaseLanes();
		}
	}

	private async ValueTask<UndoResult> RunNodeAsync(UndoNode node, UndoReadiness? known, CancellationToken cancellationToken)
	{
		UndoReadiness readiness;

		try
		{
			readiness =
				known
				?? await UndoEntryInvoker
					.CheckAsync(tracker, entry: node.Entry, redo, fallback: node.FallbackDispatcher, cancellationToken)
					.ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return Canceled(node);
		}
		catch (Exception exception)
		{
			return Fail(node, exception);
		}

		if (readiness.Kind != UndoReadinessKind.Ready)
			return Refuse(node, readiness);

		try
		{
			await UndoEntryInvoker
				.RunAsync(tracker, entry: node.Entry, redo, fallback: node.FallbackDispatcher, cancellationToken)
				.ConfigureAwait(true);
		}
		catch (UndoRefusedException refused)
		{
			return Refuse(node, refused.Readiness);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return Canceled(node);
		}
		catch (Exception exception)
		{
			return Fail(node, exception);
		}

		return Apply(node);
	}

	/// <summary>
	/// Marks every history of the entry as running, which holds back the records that arrive from outside.
	/// </summary>
	private void BeginLocked(UndoNode node)
	{
		_busy = node.Histories;

		foreach (UndoHistory busy in _busy)
			busy.RunCount++;
	}

	/// <summary>
	/// Refuses a call from inside a run that holds the history, or the history of the entry it would move, which names
	/// that entry.
	/// </summary>
	private UndoResult Reentry()
	{
		UndoNode? newest;

		lock (tracker.Gate)
			newest = history.NewestLocked(redo);

		return new UndoResult(UndoOutcome.Refused, newest?.Description, ReentryMessage) { Author = newest?.Author };
	}

	private static UndoResult NotByAuthor(UndoNode node, string expected)
	{
		string message = node.Author is { } actual
			? $"'{node.Description}' was made by '{actual}', not by '{expected}'."
			: $"'{node.Description}' has no author, so it was not made by '{expected}'.";

		return new UndoResult(UndoOutcome.NotByAuthor, node.Description, message) { Author = node.Author };
	}

	private UndoResult NothingToApplyLocked()
	{
		string message =
			redo ? "Nothing to redo."
			: history.BarrierDescriptionLocked is { } barrier ? $"Nothing to undo after {barrier}."
			: "Nothing to undo.";

		return new UndoResult(UndoOutcome.NothingToApply, Description: null, message);
	}

	/// <summary>
	/// Finds the first history where an entry sits above the spanning entry, which the entry cannot run past.
	/// </summary>
	private UndoResult? BlockingLocked(UndoNode node)
	{
		foreach (UndoHistory spanned in node.Histories)
		{
			List<UndoNode> list = spanned.ListLocked(redo);
			int above = list.Count - 1 - list.IndexOf(node);

			if (above == 0)
				continue;

			return new UndoResult(
				UndoOutcome.Refused,
				node.Description,
				$"'{node.Description}' is covered by {above} newer {(above == 1 ? "step" : "steps")} of '{spanned.Key}', the newest being '{list[^1].Description}'."
			)
			{
				Author = node.Author,
				BlockingHistory = spanned,
				BlockingDescription = list[^1].Description,
				BlockingEntryCount = above,
			};
		}

		return null;
	}

	/// <summary>
	/// Cuts a group that spans histories into one group for each history, and keeps the part of this history
	/// to run alone.
	/// </summary>
	/// <remarks>
	/// The part is checked before anything is cut, so a part that is blocked leaves the step whole.
	/// </remarks>
	private async ValueTask<(UndoNode? Part, UndoResult? Refusal, UndoReadiness? Readiness)> CutAsync(
		UndoNode whole,
		CancellationToken cancellationToken
	)
	{
		if (whole.Entry is not UndoGroupEntry group)
		{
			return (
				null,

				new UndoResult(
					UndoOutcome.Refused,
					whole.Description,
					$"'{whole.Description}' is one change across several histories, so it cannot be cut."
				)
				{
					Author = whole.Author,
				},

				null
			);
		}

		// A child that touches several histories ties them together, so the part of this history is the set of histories that it belongs to.
		UndoHistory[] tied = group.Partition(whole.Histories).First(set => set.Contains(history));

		if (tied.Length > 1)
		{
			return (
				null,

				new UndoResult(
					UndoOutcome.Refused,
					whole.Description,
					$"'{whole.Description}' is one change across {string.Join(", ", tied.Select(tiedHistory => $"'{tiedHistory.Key}'"))}, so it cannot be cut."
				)
				{
					Author = whole.Author,
				},

				null
			);
		}

		UndoReadiness? readiness = null;

		try
		{
			UndoReadiness answer = await UndoEntryInvoker
				.CheckAsync(tracker, entry: group.Subset(tied), redo: false, fallback: whole.FallbackDispatcher, cancellationToken)
				.ConfigureAwait(true);

			if (answer.Kind == UndoReadinessKind.Blocked)
				return (null, new UndoResult(UndoOutcome.Refused, whole.Description, answer.Reason) { Author = whole.Author }, null);

			readiness = answer;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return (null, Canceled(whole), null);
		}
		catch (Exception)
		{
			// The part checks itself again once it is cut, and a check that throws then ends the run as a failure of the history that it cut.
		}

		return (Split(whole, group), null, readiness);
	}

	private UndoNode Split(UndoNode whole, UndoGroupEntry group)
	{
		UndoNode? own = null;

		lock (tracker.Gate)
		{
			foreach (UndoHistory[] tied in group.Partition(whole.Histories))
			{
				UndoNode part = new(
					entry: group.Subset(tied),
					description: whole.Description,
					author: whole.Author,
					histories: tied,
					before: [.. tied.Select(whole.BeforeOf)],
					after: whole.After,
					isGroup: true
				);

				foreach (UndoHistory spanned in tied)
				{
					List<UndoNode> list = spanned.ListLocked(redo: false);

					list[list.IndexOf(whole)] = part;
					changes.MarkChanged(spanned);

					if (spanned == history)
						own = part;
					else
						spanned.RunCount--;
				}
			}

			// The children now belong to the parts, so the whole is dropped without disposing them.
			whole.IsRemoved = true;
			_busy = [history];
		}

		foreach (UndoHistory spanned in whole.Histories.Where(spanned => spanned != history))
		{
			_ = _held.Remove(spanned);
			_ = spanned.Lane.Release();
		}

		return own ?? throw new InvalidOperationException("The history is not one of the histories of its newest entry.");
	}

	private UndoResult Apply(UndoNode node)
	{
		bool hasNoRedo = !redo && !node.Entry.CanRedo;

		lock (tracker.Gate)
		{
			foreach (UndoHistory spanned in node.Histories)
			{
				_ = spanned.ListLocked(redo).Remove(node);

				if (hasNoRedo)
					spanned.ClearRedoLocked(changes);
				else
					spanned.ListLocked(!redo).Add(node);

				spanned.CurrentRevision = redo ? node.After : node.BeforeOf(spanned);
				spanned.CanMerge = false;

				changes.MarkChanged(spanned);
			}

			if (hasNoRedo)
			{
				node.IsRemoved = true;
				changes.Dispose(node);
			}
		}

		return new UndoResult(UndoOutcome.Applied, node.Description, Message: null) { Author = node.Author };
	}

	private UndoResult Refuse(UndoNode node, UndoReadiness readiness)
	{
		if (readiness.Kind == UndoReadinessKind.Obsolete)
		{
			lock (tracker.Gate)
				node.RemoveEverywhereLocked(changes);
		}

		return new UndoResult(UndoOutcome.Refused, node.Description, readiness.Reason) { Author = node.Author };
	}

	private UndoResult Fail(UndoNode node, Exception exception)
	{
		string description = $"the failed {(redo ? "redo" : "undo")} of \"{node.Description}\"";

		lock (tracker.Gate)
		{
			node.RemoveEverywhereLocked(changes);

			foreach (UndoHistory spanned in node.Histories)
				spanned.BarrierLocked(description, changes);
		}

		return new UndoResult(UndoOutcome.Failed, node.Description, exception.Message) { Author = node.Author, Exception = exception };
	}

	private static UndoResult Canceled(UndoNode? node) =>
		new(UndoOutcome.Canceled, node?.Description, "The operation was canceled.") { Author = node?.Author };

	/// <summary>Ends the run, frees the histories, applies the records that waited and releases the lanes.</summary>
	private void End()
	{
		Volatile.Write(ref _isEnded, true);

		try
		{
			lock (tracker.Gate)
			{
				foreach (UndoHistory busy in _busy)
					busy.RunCount--;

				_busy = [];

				tracker.FlushDeferredLocked(changes);
			}
		}
		finally
		{
			ReleaseLanes();
		}
	}

	private void ReleaseLanes()
	{
		foreach (UndoHistory held in _held)
			_ = held.Lane.Release();

		_held.Clear();
	}
}
