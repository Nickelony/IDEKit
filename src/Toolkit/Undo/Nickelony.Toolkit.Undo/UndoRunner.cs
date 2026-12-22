namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Runs one undo or redo of a history: it takes the lanes, asks the rules and the entries, runs the step and moves it to
/// the opposite list; or it reverts the entries of a group that no list holds yet.
/// </summary>
/// <remarks>
/// <para>
/// The run holds one lane for each history of the step, taken in the order of the creation sequence numbers,
/// so two runs over the same histories cannot wait for each other. It confirms that the call still chooses the step and
/// that nothing lies in its way before it checks anything, and it marks every history as running so that a record from
/// outside waits until the run ends.
/// </para>
/// <para>
/// The run marks its async flow, so a recorder in that flow knows that a change belongs to the running entry.
/// The same mark tells a call that an entry, a check or a handler makes from inside the run that the run, or a run that
/// this run started inside of, holds the lane of its history, or of a history that the step of the call spans, so
/// the call is refused instead of waiting for a run that waits for it.
/// An entry that fails after it changed state, a check that throws, and a child that throws after an earlier child
/// changed state each end the run as a failure with a barrier.
/// </para>
/// </remarks>
internal sealed class UndoRunner(UndoTracker tracker, UndoRunRequest request, UndoChangeSet changes, UndoRunner? outer)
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

	private bool IsRedo => request.IsRedo;

	private string Verb => IsRedo ? "redone" : "undone";

	private UndoTimeline Timeline => tracker.Timeline;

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
		if (_outer?.Holds(request.History) == true)
			return Reentry();

		tracker.MarkRun(this);

		try
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (await AcquireAsync(cancellationToken).ConfigureAwait(true) is { } early)
				return early;

			UndoNode node = _node ?? throw new InvalidOperationException("The run holds its histories without a step.");

			return request.IsHereOnly && node.IsSpanning
				? await RunPartAsync(node, cancellationToken).ConfigureAwait(true)
				: await RunNodeAsync(node, known: null, cancellationToken).ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return Canceled();
		}
		finally
		{
			End();
		}
	}

	/// <summary>
	/// Undoes the entries of a group that a revert closed, which no list holds yet, while the run holds every history they
	/// touch.
	/// </summary>
	/// <param name="group">The group, which keeps its places until the revert ends.</param>
	/// <param name="histories">
	/// The histories the entries touched when the group closed, in the order of the creation sequence numbers.
	/// </param>
	/// <remarks>
	/// <para>
	/// The caller creates the run with the first of <paramref name="histories"/>, which this path does not read. The
	/// lanes are taken in order, so the revert cannot wait for a run that waits for it, and the entries run without a
	/// token, because a group half reverted is worse than one reverted.
	/// </para>
	/// <para>
	/// A barrier or a clear can drop entries of the group until the run holds the histories. A revert that runs the rest
	/// answers <see cref="UndoOutcome.Incomplete"/>, because the document keeps what the dropped entries did. A refusal
	/// commits the group through the tracker, which waits for this run to end, so a barrier or a clear that lands before the
	/// commit still drops entries.
	/// </para>
	/// </remarks>
	internal async ValueTask<UndoResult> RevertAsync(UndoGroup group, UndoHistory[] histories)
	{
		if (_outer is { } outer && histories.Any(outer.Holds))
			return tracker.KeepGroup(group, histories, UndoOutcome.Refused, ReentryMessage);

		tracker.MarkRun(this);

		UndoNode? node = null;

		try
		{
			await TakeLanesAsync(histories, CancellationToken.None).ConfigureAwait(true);

			UndoStep? blocking;
			bool isRefused;

			lock (tracker.Gate)
			{
				BeginLocked(histories);

				// The group had entries when it closed, so only a barrier or a clear emptied it, and the document keeps what they did.
				if (group.Content.Changes.Count == 0)
				{
					Timeline.Close(group.Content, changes);
					return group.Incomplete(anyTakenBack: false);
				}

				node = group.Content.ToNode();
				blocking = tracker.FindBlockingStepLocked(node, whole: group.Content);

				// A change that waits for another run would land over the revert.
				isRefused = blocking is not null || tracker.HasDeferredLocked(node);
				group.Content.IsReverting = !isRefused;
			}

			if (isRefused)
			{
				string message =
					$"Another change reached the history after \"{group.Description}\" began, so taking it back would undo over that change. "
					+ "Nothing was taken back, and the group commits as its disposal would.";

				return Keep(message) with { BlockingStep = blocking };
			}

			UndoStepRunner playback = new(tracker, node, redo: false);
			UndoReadiness readiness = await playback.CheckAsync(CancellationToken.None).ConfigureAwait(true);

			if (readiness.Kind != UndoReadinessKind.Ready)
				return Keep(readiness.Reason);

			await playback.RunAsync(CancellationToken.None).ConfigureAwait(true);

			// The point is lost while the run holds the histories, so a save that waits for the run to end stays.
			lock (tracker.Gate)
				Timeline.Revert(group.Content, node, changes);

			return group.Content.DropCause is null
				? new UndoResult(UndoOutcome.Applied, group.Description, Message: null)
				: group.Incomplete(anyTakenBack: true);
		}
		catch (UndoRefusedException refused)
		{
			// An entry that refuses before any child of the group changed state leaves the group whole, as a refused undo does.
			return Keep(refused.Readiness.Reason);
		}
		catch (Exception exception)
		{
			lock (tracker.Gate)
			{
				// The state that the entries left cannot be trusted, as after a failed undo, so the barrier drops them from the group.
				Timeline.Settle(group.Content, changes);

				if (node is not null)
					BarLocked(node, "revert");

				Timeline.Close(group.Content, changes);
			}

			return Failed(group.Description, exception);
		}
		finally
		{
			End();
		}

		UndoResult Keep(string? message)
		{
			lock (tracker.Gate)
				Timeline.Settle(group.Content, changes);

			return tracker.KeepGroup(group, histories, UndoOutcome.Refused, message);
		}
	}

	/// <summary>Takes the lanes of the step that the call chooses, and marks the step as running.</summary>
	/// <returns>Why the step does not run, or <see langword="null"/> when it is ready for its checks.</returns>
	private async ValueTask<UndoResult?> AcquireAsync(CancellationToken cancellationToken)
	{
		while (true)
		{
			UndoNode? node;

			await TakeLanesAsync([request.History], cancellationToken).ConfigureAwait(true);

			lock (tracker.Gate)
			{
				node = request.ChooseLocked();

				if (node is null)
					return NothingToApplyLocked();

				// A record takes the same lock, and the run holds the history from here on, so nothing can slip into the way of a step that was free.
				if (!node.IsSpanning)
					return StartLocked(node);
			}

			// The lanes of a spanning step are taken in the order of the sequence numbers, so the lane of this history goes back first.
			ReleaseLanes();

			// A step that covers a history of a run of this flow would wait for the lane of that run, which waits for this call.
			if (_outer is { } outer && node.Histories.Any(outer.Holds))
				return Reentry();

			await TakeLanesAsync(node.Histories, cancellationToken).ConfigureAwait(true);

			lock (tracker.Gate)
			{
				if (request.ChooseLocked() == node)
					return StartLocked(node);
			}

			ReleaseLanes();
		}
	}

	private async ValueTask TakeLanesAsync(IReadOnlyList<UndoHistory> histories, CancellationToken cancellationToken)
	{
		foreach (UndoHistory history in histories)
		{
			await history.Lane.WaitAsync(cancellationToken).ConfigureAwait(true);
			_held.Add(history);
		}
	}

	private UndoResult? StartLocked(UndoNode node)
	{
		if (RefuseLocked(node) is { } refusal)
			return refusal;

		_node = node;

		BeginLocked(node.Histories);
		Timeline.BeginRun(node);

		return null;
	}

	/// <summary>Marks histories as running, which holds back the records that arrive from outside.</summary>
	private void BeginLocked(IReadOnlyList<UndoHistory> histories)
	{
		_busy = [.. histories];

		foreach (UndoHistory busy in _busy)
			busy.RunCount++;
	}

	/// <summary>
	/// Asks the rules whether the step may run now, or the part of it that the call wants, before any entry is asked.
	/// </summary>
	private UndoResult? RefuseLocked(UndoNode node)
	{
		if (request.Author is { } author && node.Authors.Count > 1)
		{
			string others = NamesOf(node.Authors.Where(other => other != author.Name));
			return Refused(node, $"'{node.Description}' was made together with {others}, so only an undo or a redo for all authors runs it.");
		}

		UndoNode part = node;

		if (request.IsHereOnly && node.IsSpanning)
		{
			if (RefuseCut(node) is { } uncut)
				return uncut;

			part = node.PartOn([request.History.List]);
		}

		if (tracker.FindBlockingStepLocked(part, whole: node) is { } blocking)
			return Refused(node, Explain(node, blocking)) with { BlockingStep = blocking };

		return tracker.HasDeferredLocked(part)
			? Refused(node, $"A later change waits for another undo or redo to end, so '{node.Description}' cannot be {Verb} yet.")
			: null;
	}

	/// <summary>Refuses to cut a step whose changes tie the history to other histories.</summary>
	private UndoResult? RefuseCut(UndoNode node)
	{
		if (!node.IsGroup)
			return Refused(node, $"'{node.Description}' is one change across several histories, so it cannot be cut.");

		// A change on several histories ties them together, so the part of this history is the set of histories that it belongs to.
		UndoStepList[] tied = node.Partition().First(set => set.Contains(request.History.List));

		return tied.Length > 1
			? Refused(node, $"'{node.Description}' is one change across {string.Join(", ", tied.Select(list => $"'{list.History.Key}'"))}, so it cannot be cut.")
			: null;
	}

	private string Explain(UndoNode node, UndoStep blocking)
	{
		// A host with one author names none, so its message has none either.
		string by = blocking.Authors is [null] ? string.Empty : $" by {NamesOf(blocking.Authors)}";
		string there = $"'{blocking.Description}'{by} in '{blocking.History.Key}'";

		if (blocking.IsInProgress)
			return $"{there} is still going on, so '{node.Description}' cannot be {Verb} yet.";

		return blocking.Node is { IsDone: false }
			? $"Redo {there} first; '{node.Description}' was made after it."
			: $"Undo {there} first; it came after '{node.Description}'.";
	}

	private static string NamesOf(IEnumerable<string?> authors) =>
		string.Join(" and ", authors.Select(author => author is null ? "the author without a name" : $"'{author}'"));

	/// <summary>
	/// Refuses a call from inside a run that holds the history, or a history of the step it would move, which names that
	/// step.
	/// </summary>
	private UndoResult Reentry()
	{
		UndoNode? node;

		lock (tracker.Gate)
			node = request.ChooseLocked();

		return new UndoResult(UndoOutcome.Refused, node?.Description, ReentryMessage) { Step = StepOf(node) };
	}

	private UndoResult NothingToApplyLocked()
	{
		string message =
			request.Step is { } step ? $"'{step.Description}' is not on the {(IsRedo ? "redo" : "undo")} list."
			: IsRedo ? "Nothing to redo."
			: request.History.List.BarrierDescription is { } barrier ? $"Nothing to undo after {barrier}."
			: "Nothing to undo.";

		return new UndoResult(UndoOutcome.NothingToApply, Description: null, message);
	}

	/// <summary>
	/// Cuts a group that spans histories into one step for each set of histories that its changes tie together, and undoes
	/// the part of this history alone.
	/// </summary>
	/// <remarks>
	/// The part is checked before anything is cut, so a part that is blocked leaves the step whole.
	/// </remarks>
	private async ValueTask<UndoResult> RunPartAsync(UndoNode whole, CancellationToken cancellationToken)
	{
		UndoStepRunner playback = new(tracker, node: whole.PartOn([request.History.List]), redo: false);
		UndoReadiness? readiness = null;

		try
		{
			UndoReadiness answer = await playback.CheckAsync(cancellationToken).ConfigureAwait(true);

			if (answer.Kind == UndoReadinessKind.Blocked)
				return Refused(whole, answer.Reason);

			readiness = answer;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return Canceled();
		}
		catch (Exception)
		{
			// The part checks itself again once it is cut, and a check that throws then ends the run as a failure of the history that it cut.
		}

		UndoHistory[] others = [.. _busy.Where(busy => busy != request.History)];

		lock (tracker.Gate)
		{
			_node = Timeline.Cut(whole, request.History.List, changes);
			_busy = [request.History];

			foreach (UndoHistory other in others)
				other.RunCount--;
		}

		foreach (UndoHistory other in others)
		{
			_ = _held.Remove(other);
			_ = other.Lane.Release();
		}

		return await RunNodeAsync(_node, readiness, cancellationToken).ConfigureAwait(true);
	}

	private async ValueTask<UndoResult> RunNodeAsync(UndoNode node, UndoReadiness? known, CancellationToken cancellationToken)
	{
		UndoStepRunner playback = new(tracker, node, IsRedo);

		try
		{
			UndoReadiness readiness = known ?? await playback.CheckAsync(cancellationToken).ConfigureAwait(true);

			if (readiness.Kind != UndoReadinessKind.Ready)
				return Refuse(node, readiness);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return Canceled();
		}
		catch (Exception exception)
		{
			return Fail(node, exception);
		}

		try
		{
			await playback.RunAsync(cancellationToken).ConfigureAwait(true);
		}
		catch (UndoRefusedException refused)
		{
			return Refuse(node, refused.Readiness);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return Canceled();
		}
		catch (Exception exception)
		{
			return Fail(node, exception);
		}

		return Apply(node);
	}

	private UndoResult Apply(UndoNode node)
	{
		lock (tracker.Gate)
		{
			Timeline.EndRun(node);
			Timeline.Move(node, IsRedo, changes);
		}

		return new UndoResult(UndoOutcome.Applied, node.Description, Message: null) { Step = StepOf(node) };
	}

	private UndoResult Refuse(UndoNode node, UndoReadiness readiness)
	{
		if (readiness.Kind == UndoReadinessKind.Obsolete)
		{
			lock (tracker.Gate)
				UndoTimeline.LeaveAlone([node], UndoDropKind.Obsolete, changes);
		}

		return Refused(node, readiness.Reason);
	}

	private UndoResult Fail(UndoNode node, Exception exception)
	{
		lock (tracker.Gate)
		{
			Timeline.EndRun(node);
			BarLocked(node, IsRedo ? "redo" : "undo");
		}

		return Failed(node.Description, exception) with { Step = StepOf(node) };
	}

	/// <summary>Ends what a failed step may have damaged, in each of its histories.</summary>
	private void BarLocked(UndoNode node, string direction)
	{
		string description = $"the failed {direction} of \"{node.Description}\"";

		foreach (UndoStepList list in node.Lists)
			Timeline.Bar(list, node.StepIn(list).Places, description, UndoDropKind.Failed, Timeline.NextNumber(), changes);
	}

	/// <summary>The step as the history that received the call shows it.</summary>
	private UndoStep? StepOf(UndoNode? node) => node?.StepIn(request.History.List);

	private UndoResult Refused(UndoNode node, string? message) => new(UndoOutcome.Refused, node.Description, message) { Step = StepOf(node) };

	private static UndoResult Failed(string description, Exception exception) =>
		new(UndoOutcome.Failed, description, exception.Message) { Exception = exception };

	private UndoResult Canceled() => new(UndoOutcome.Canceled, _node?.Description, "The operation was canceled.") { Step = StepOf(_node) };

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

				// What follows was not asked for by the call: other flows took the step along or recorded meanwhile.
				changes.RequestedBy = null;

				if (_node is { } node)
				{
					Timeline.EndRun(node);
					Timeline.Settle(node, changes);
				}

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
