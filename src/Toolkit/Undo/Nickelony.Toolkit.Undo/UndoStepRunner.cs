namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Checks and runs the entries of one step in one direction, and says how that ended.
/// </summary>
/// <remarks>
/// <para>
/// The changes undo in reverse order and redo in the order they were made. The check asks each entry in the order in which
/// they would run. The first blocked answer refuses the run. An entry that is obsolete counts as gone, so the others run
/// without it, and only a step with no other entry is refused. In a redo, what was made over such an entry is gone as well.
/// </para>
/// <para>
/// The rules are asked again right before the first entry, on the thread of that entry, so nothing that was recorded while
/// the entries were asked is run over. Until then, a refusal and a cancellation leave everything as it was. A run that has
/// completed one entry never cancels the later ones, because a step half applied is worse than one applied.
/// </para>
/// </remarks>
/// <param name="tracker">The tracker of the histories.</param>
/// <param name="run">What the run holds, which marks the flow of each entry.</param>
/// <param name="playback">The changes that run.</param>
/// <param name="refuseLocked">
/// Asks the rules under the lock whether the first entry may run, and answers why not or <see langword="null"/>.
/// </param>
internal sealed class UndoStepRunner(
	UndoTracker tracker,
	UndoRun run,
	UndoPlayback playback,
	Func<UndoResult?> refuseLocked
)
{
	private readonly UndoChange[] _changes = playback.IsRedo ? [.. playback.Part.Changes] : [.. playback.Part.Changes.Reverse()];

	private readonly HashSet<UndoChange> _gone = [];

	// What a redo will never bring back, in each history, up to the change that is asked or run at this moment.
	private readonly Dictionary<UndoStepList, UndoPlaceSet> _missing = [];

	// Why the first entry that is gone cannot run, which speaks for the others: a step can have thousands.
	private string? _reason;

	/// <summary>
	/// The changes whose entries can never run again, because they answered so or because a redo leaves out what they were made
	/// over. They leave at the end of the run, which <see cref="ReviewLocked"/> decides.
	/// </summary>
	internal IReadOnlySet<UndoChange> Gone => _gone;

	/// <summary>Whether no change is left that could run, so the whole step is gone.</summary>
	internal bool IsAllGone => _gone.Count == _changes.Length;

	/// <summary>Whether every entry that was undone can be done again.</summary>
	internal bool CanRedo { get; private set; } = true;

	private string Description => playback.Part.Description;

	internal async ValueTask<UndoResult> RunAsync(CancellationToken cancellationToken)
	{
		bool isChanged = false;

		try
		{
			if (await CheckAsync(cancellationToken).ConfigureAwait(true) is { } blocked)
				return Refuse(blocked.Reason);

			lock (tracker.Gate)
				Array.ForEach([.. _changes.Except(_gone)], playback.Ahead.Enqueue);

			// The check noted all of them, and only those from before a change count in its turn.
			_missing.Clear();

			foreach (UndoChange change in _changes)
			{
				if (_gone.Contains(change))
				{
					NoteMissing(change);
					continue;
				}

				// An entry before it can have answered only as it ran.
				if (IsMadeOverMissing(change))
				{
					lock (tracker.Gate)
						_ = playback.Ahead.Dequeue();

					AddGone(change);
					continue;
				}

				try
				{
					if (await TurnAsync(change, isChanged ? CancellationToken.None : cancellationToken).ConfigureAwait(true) is { } refusal)
						return refusal;

					isChanged = true;
				}
				catch (UndoRefusedException refused) when (refused.Readiness.Kind == UndoReadinessKind.Obsolete)
				{
					// It changed nothing, so the step is not half applied, whatever ran before it.
					lock (tracker.Gate)
						playback.Turning = null;

					AddGone(change, refused.Readiness);
				}
			}

			return IsAllGone ? Refuse(_reason) : new UndoResult(UndoOutcome.Applied, Description, _reason);
		}
		catch (UndoRefusedException refused) when (!isChanged)
		{
			return Refuse(refused.Readiness.Reason);
		}
		catch (OperationCanceledException) when (!isChanged && cancellationToken.IsCancellationRequested)
		{
			return Cancel();
		}
		catch (Exception exception)
		{
			// A refusal or a cancellation after an earlier entry changed state leaves the step half applied, which only a failure reports.
			Exception cause = isChanged && exception is UndoRefusedException or OperationCanceledException
				? new InvalidOperationException(
					$"An entry stopped after an earlier child of '{Description}' had changed state: {tracker.Host.ReadMessage(exception)}",
					exception
				)
				: exception;

			return new UndoResult(UndoOutcome.Failed, Description, tracker.Host.ReadMessage(cause)) { Exception = cause };
		}
	}

	/// <summary>
	/// Decides under the lock which entries leave: those that are gone from a step that ran, and a step of which all are gone.
	/// </summary>
	/// <remarks>
	/// What came over such a step meanwhile can be the reason why its entries find nothing, and its undo then brings back
	/// what they need. So the step stays, and the refusal names what is in the way.
	/// </remarks>
	/// <param name="result">What the run answered.</param>
	/// <returns>What the run answers after all.</returns>
	internal UndoResult ReviewLocked(UndoResult result)
	{
		if (IsAllGone && refuseLocked() is { } covered)
			result = covered with { Message = result.MessageWith(covered.Message) };
		else if (IsAllGone || result.Outcome == UndoOutcome.Applied)
			return result;

		_gone.Clear();
		return result;
	}

	/// <summary>Asks every entry whether it can run, so the run knows all that are gone before the first one runs.</summary>
	/// <returns>The first answer that keeps the step from running now, or <see langword="null"/> for none.</returns>
	private async ValueTask<UndoReadiness?> CheckAsync(CancellationToken cancellationToken)
	{
		UndoReadiness? blocked = null;

		// Each entry sees the part that is filled so far, because a list for each one would grow with the square of the step.
		IUndoEntry[] ahead = new IUndoEntry[_changes.Length];
		int count = 0;

		foreach (UndoChange change in _changes)
		{
			if (IsMadeOverMissing(change))
			{
				AddGone(change);
				continue;
			}

			run.EntriesAhead = new ArraySegment<IUndoEntry>(ahead, 0, count);

			UndoReadiness readiness = await AskAsync(change, cancellationToken).ConfigureAwait(true);

			if (readiness.Kind == UndoReadinessKind.Obsolete)
			{
				AddGone(change, readiness);
				continue;
			}

			ahead[count++] = change.Entry;

			if (readiness.Kind == UndoReadinessKind.Blocked)
				blocked ??= readiness with { Reason = Explain(change, readiness) };
		}

		run.EntriesAhead = [];
		return blocked;
	}

	/// <summary>Asks one entry, where one that throws cannot run now: nothing ran, so nothing is damaged.</summary>
	private async ValueTask<UndoReadiness> AskAsync(UndoChange change, CancellationToken cancellationToken)
	{
		IUndoEntry entry = change.Entry;

		try
		{
			return await UndoEntryInvoker
				.InvokeAsync(tracker, run, change, () => playback.IsRedo ? entry.CheckRedoAsync(cancellationToken) : entry.CheckUndoAsync(cancellationToken))
				.ConfigureAwait(true);
		}
		catch (UndoRefusedException refused)
		{
			return refused.Readiness;
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
		{
			tracker.Host.ReportFault(exception);
			return UndoReadiness.Blocked(tracker.Host.ReadMessage(exception));
		}
	}

	/// <summary>Runs one entry, whose turn begins and ends on the thread of the entry.</summary>
	/// <returns>Why the entry was not called, or <see langword="null"/> once it ran.</returns>
	private ValueTask<UndoResult?> TurnAsync(UndoChange change, CancellationToken cancellationToken)
	{
		return UndoEntryInvoker.InvokeAsync(
			tracker,
			run,
			change,

			async () =>
			{
				if (BeginTurn(change, cancellationToken) is { } refusal)
					return refusal;

				if (playback.IsRedo)
					await change.Entry.RedoAsync(cancellationToken).ConfigureAwait(true);
				else
					await change.Entry.UndoAsync(cancellationToken).ConfigureAwait(true);

				lock (tracker.Gate)
					tracker.Timeline.EndTurn(playback);

				if (!playback.IsRedo)
					CanRedo &= change.CanRedo(tracker.Host.ReportFault);

				return null;
			}
		);
	}

	private UndoResult? BeginTurn(UndoChange change, CancellationToken cancellationToken)
	{
		UndoChangeSet changes = new() { RequestedBy = playback.RequestedBy };

		if (tracker.Change(() => BeginTurnLocked(change, changes, cancellationToken)) is { } refusal)
			return refusal;

		// A part that was cut off its step, and a group that lost all it had in a history, leave the lanes of the others to them.
		run.ReleaseLanes(except: playback.Part.Histories);

		// The entry can take long, and a host shows the lists and whether anything is unsaved meanwhile.
		changes.Complete(tracker);
		return null;
	}

	private UndoResult? BeginTurnLocked(UndoChange change, UndoChangeSet changes, CancellationToken cancellationToken)
	{
		if (!playback.HasTurned)
		{
			if (cancellationToken.IsCancellationRequested)
				return Cancel();

			if (refuseLocked() is { } refusal)
				return refusal;
		}

		tracker.Timeline.BeginTurn(playback, change, changes);
		return null;
	}

	private UndoResult Refuse(string? reason) => new(UndoOutcome.Refused, Description, reason);

	private UndoResult Cancel() => new(UndoOutcome.Canceled, Description, "The operation was canceled.");

	private void AddGone(UndoChange change, UndoReadiness readiness)
	{
		_reason ??= Explain(change, readiness);
		AddGone(change);
	}

	private void AddGone(UndoChange change)
	{
		_ = _gone.Add(change);
		NoteMissing(change);
	}

	private void NoteMissing(UndoChange change)
	{
		if (!playback.IsRedo)
			return;

		foreach (UndoStepList list in change.Lists)
		{
			if (!_missing.TryGetValue(list, out UndoPlaceSet? places))
				_missing.Add(list, places = new UndoPlaceSet());

			places.Add(change.Places);
		}
	}

	/// <summary>
	/// Whether a redo leaves out what the change was made over. Its undo would then bring back a state that the redo did not
	/// make, and only an entry whose checks compare the content finds that out itself.
	/// </summary>
	/// <remarks>The entries are redone in the order they were made, so what is left out by now came before the change.</remarks>
	private bool IsMadeOverMissing(UndoChange change) =>
		!change.ChecksContent
		&& change.Lists.Any(list => _missing.TryGetValue(list, out UndoPlaceSet? places) && places.Overlaps(change.Places));

	private string? Explain(UndoChange change, UndoReadiness readiness) =>
		playback.Part.IsGroup ? $"{change.Description}: {readiness.Reason}" : readiness.Reason;
}
