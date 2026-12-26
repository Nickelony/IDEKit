namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Checks and runs the entries of one step in one direction, and says how that ended.
/// </summary>
/// <remarks>
/// <para>
/// The changes undo in reverse order and redo in the order they were made. The check asks each entry in the order in
/// which they would run. The first blocked answer refuses the run. An entry that is obsolete counts as gone, so the
/// others run without it, and only a step with no other entry is refused. What would run after it at the same place is
/// gone as well. An undo of a capture that has another change in its middle runs whole or not at all.
/// </para>
/// <para>
/// The rules are asked again right before the first entry, on the thread of that entry, so nothing that was recorded while
/// the entries were asked is run over. Until then, a refusal and a cancellation leave everything as it was. A run that has
/// completed one entry never cancels the later ones, because a step half applied is worse than one applied.
/// </para>
/// <para>
/// When a later entry changes nothing and stops, those that ran run back, the last one first, so the run ends as a
/// refusal that leaves everything as it was. The histories stay with the run until then, and the lists never moved.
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

	// Whether the run undoes a capture with another change in its middle, for which only the way of an undo is known.
	private readonly bool _isUndoOnly = !playback.IsRedo && !playback.Part.HasWayBack;

	private readonly HashSet<UndoChange> _gone = [];

	// The changes whose entries ran, with the one that runs back first at the top.
	private readonly Stack<UndoChange> _ran = new();

	// Whether entries ran and all of them ran back.
	private bool _isTakenBack;

	// What entries that can never run leave as it is, in each history, up to the change that is asked or run at this moment.
	private readonly Dictionary<UndoStepList, UndoPlaceSet> _missing = [];

	// Why the first entry that is gone cannot run, which speaks for the others: a step can have thousands.
	private string? _reason;

	/// <summary>
	/// The changes whose entries can never run again, because they answered so or because one that did would have run
	/// before them at the same place. They leave at the end of the run, which <see cref="ReviewLocked"/> decides.
	/// </summary>
	internal IReadOnlySet<UndoChange> Gone => _gone;

	/// <summary>Whether no change is left that could run, so the whole step is gone.</summary>
	internal bool IsAllGone => _gone.Count == _changes.Length;

	/// <summary>Whether every entry that was undone can be done again.</summary>
	internal bool CanRedo { get; private set; } = true;

	/// <summary>Whether the entries that ran can run back, as far as the entries and their order tell.</summary>
	private bool HasWayBack => CanRedo && !_isUndoOnly;

	private string Description => playback.Part.Description;

	internal async ValueTask<UndoResult> RunAsync(CancellationToken cancellationToken)
	{
		UndoChange? turning = null;

		try
		{
			if (await CheckAsync(cancellationToken).ConfigureAwait(true) is { } blocked)
				return Refuse(blocked.Reason);

			lock (tracker.Gate)
				Array.ForEach([.. _changes.Except(_gone)], playback.Ahead.Enqueue);

			// The check saw to them, so from here on only what an entry says as it runs counts.
			_missing.Clear();

			foreach (UndoChange change in _changes)
			{
				if (_gone.Contains(change))
					continue;

				// An entry before it answered only as it ran, so one that looks at the content looks again.
				if (IsAtMissing(change))
				{
					UndoReadiness? readiness = change.ChecksContent
						? await AskAsync(change, playback.IsRedo, _ran.Count > 0 ? CancellationToken.None : cancellationToken).ConfigureAwait(true)
						: null;

					if (readiness is { Kind: UndoReadinessKind.Blocked } blocking)
						return await TakeBackAsync(Refuse(Explain(change, blocking))).ConfigureAwait(true);

					if (readiness is not { Kind: UndoReadinessKind.Ready })
					{
						lock (tracker.Gate)
							_ = playback.Ahead.Dequeue();

						AddGone(change);
						continue;
					}
				}

				try
				{
					turning = change;

					if (await TurnAsync(change, _ran.Count > 0 ? CancellationToken.None : cancellationToken).ConfigureAwait(true) is { } refusal)
						return await TakeBackAsync(refusal).ConfigureAwait(true);

					_ran.Push(change);
				}
				catch (UndoRefusedException refused) when (refused.Readiness.Kind == UndoReadinessKind.Obsolete && !_isUndoOnly)
				{
					// It changed nothing, so the step is not half applied, whatever ran before it.
					lock (tracker.Gate)
						playback.Turning = null;

					AddGone(change, refused.Readiness);
				}
			}

			return IsAllGone ? Refuse(_reason) : new UndoResult(UndoOutcome.Applied, Description, _reason);
		}
		catch (UndoRefusedException refused) when (_ran.Count == 0)
		{
			return Refuse(refused.Readiness.Reason);
		}
		catch (OperationCanceledException) when (_ran.Count == 0 && cancellationToken.IsCancellationRequested)
		{
			return Cancel();
		}
		catch (Exception exception)
		{
			if (turning is not null && await IsUnchangedAsync(turning, exception).ConfigureAwait(true))
			{
				UndoResult result = await TakeBackAsync(Refuse(tracker.Host.ReadMessage(exception)), exception).ConfigureAwait(true);

				// A refusal carries no exception, so the host hears of it here.
				if (result.Exception is null && exception is not UndoRefusedException)
					tracker.Host.ReportFault(exception);

				return result;
			}

			return _ran.Count > 0 && exception is OperationCanceledException
				? FailHalfway(tracker.Host.ReadMessage(exception), exception)
				: Fail(exception);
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
		if ((IsAllGone || _isTakenBack) && refuseLocked() is { } covered)
			result = covered with { Message = result.MessageWith(covered.Message) };
		else if (IsAllGone || result.Outcome == UndoOutcome.Applied)
			return result;

		_gone.Clear();
		return result;
	}

	/// <summary>
	/// Whether the entry that ended the run changed nothing, as a refusal says. After any other exception only an entry
	/// whose checks compare the content can tell, by being ready for the same call again.
	/// </summary>
	private async ValueTask<bool> IsUnchangedAsync(UndoChange change, Exception exception)
	{
		if (exception is UndoRefusedException)
			return true;

		if (!change.ChecksContent)
			return false;

		lock (tracker.Gate)
			tracker.Timeline.EndTurn(playback);

		return await AskAsync(change, playback.IsRedo, CancellationToken.None).ConfigureAwait(true) is { Kind: UndoReadinessKind.Ready };
	}

	/// <summary>
	/// Runs the entries that ran back, the last one first, so a step of which one entry cannot run stays as it was.
	/// </summary>
	/// <param name="refusal">What the run answers once everything is back.</param>
	/// <param name="exception">What the entry threw, or <see langword="null"/> when it was not called.</param>
	/// <returns><paramref name="refusal"/>, or a failure when one of them did not run back.</returns>
	private async ValueTask<UndoResult> TakeBackAsync(UndoResult refusal, Exception? exception = null)
	{
		lock (tracker.Gate)
		{
			playback.Turning = null;
			playback.Ahead.Clear();
		}

		// Nothing ran before the first entry, so nothing keeps that one from its refusal.
		if (_ran.Count == 0)
			return refusal;

		string? obstacle = HasWayBack ? null : "one of them has no way back.";

		while (obstacle is null && _ran.TryPop(out UndoChange? change))
			obstacle = await TurnBackAsync(change).ConfigureAwait(true);

		_isTakenBack = obstacle is null;

		if (_ran.Count > 0)
			obstacle += $" What else stays as it is now: {UndoStep.NameParts(_ran.Select(change => change.Description))}.";

		return _isTakenBack ? refusal : FailHalfway(refusal.MessageWith($"What ran before it could not be taken back: {obstacle}"), exception);
	}

	/// <summary>Runs one entry in the other direction, unless its check or a change over it keeps it from that.</summary>
	/// <returns>Why the entry did not run back, or <see langword="null"/> once it did.</returns>
	private async ValueTask<string?> TurnBackAsync(UndoChange change)
	{
		UndoReadiness readiness = await AskAsync(change, !playback.IsRedo, CancellationToken.None).ConfigureAwait(true);

		if (readiness.Kind != UndoReadinessKind.Ready)
			return Explain(change, readiness);

		try
		{
			return await UndoEntryInvoker.InvokeAsync(
				tracker,
				run,
				change,

				async () =>
				{
					lock (tracker.Gate)
					{
						if (playback.FindTouch(change) is { } touch)
							return touch;

						playback.Turning = change;
					}

					await CallAsync(change.Entry, !playback.IsRedo, CancellationToken.None).ConfigureAwait(true);

					lock (tracker.Gate)
						tracker.Timeline.EndTurn(playback);

					return null;
				}
			).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			if (exception is not UndoRefusedException)
				tracker.Host.ReportFault(exception);

			return tracker.Host.ReadMessage(exception);
		}
	}

	/// <summary>Asks every entry whether it can run, so the run knows all that are gone before the first one runs.</summary>
	/// <returns>The first answer that keeps the step from running now, or <see langword="null"/> for none.</returns>
	private async ValueTask<UndoReadiness?> CheckAsync(CancellationToken cancellationToken)
	{
		UndoReadiness? blocked = null;

		// Each entry sees the part that is filled so far, because a list for each one would grow with the square of the step.
		UndoEntryList ahead = new(_changes.Length);
		run.EntriesAhead = ahead;

		foreach (UndoChange change in _changes)
		{
			if (!change.ChecksContent && IsAtMissing(change))
			{
				AddGone(change);
				continue;
			}

			UndoReadiness readiness = await AskAsync(change, playback.IsRedo, cancellationToken).ConfigureAwait(true);

			if (readiness.Kind == UndoReadinessKind.Obsolete)
			{
				AddGone(change, readiness);
				continue;
			}

			ahead.Add(change.Entry);

			if (readiness.Kind == UndoReadinessKind.Blocked)
				blocked ??= readiness with { Reason = Explain(change, readiness) };
		}

		run.EntriesAhead = [];

		// The capture and what came in its middle cannot stay without each other, so such a step runs whole or not at all.
		if (blocked is null && _isUndoOnly && _gone.Count > 0)
			_gone.UnionWith(_changes);

		return blocked;
	}

	/// <summary>Asks one entry, where one that throws cannot run now: nothing ran, so nothing is damaged.</summary>
	private async ValueTask<UndoReadiness> AskAsync(UndoChange change, bool redo, CancellationToken cancellationToken)
	{
		IUndoEntry entry = change.Entry;

		try
		{
			return await UndoEntryInvoker
				.InvokeAsync(tracker, run, change, () => redo ? entry.CheckRedoAsync(cancellationToken) : entry.CheckUndoAsync(cancellationToken))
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

				await CallAsync(change.Entry, playback.IsRedo, cancellationToken).ConfigureAwait(true);

				lock (tracker.Gate)
					tracker.Timeline.EndTurn(playback);

				if (!playback.IsRedo)
					CanRedo &= change.CanRedo(tracker.Host.ReportFault);

				return null;
			}
		);
	}

	private static ValueTask CallAsync(IUndoEntry entry, bool redo, CancellationToken cancellationToken) =>
		redo ? entry.RedoAsync(cancellationToken) : entry.UndoAsync(cancellationToken);

	private UndoResult? BeginTurn(UndoChange change, CancellationToken cancellationToken)
	{
		UndoChangeSet changes = new() { RequestedBy = playback.RequestedBy };

		if (tracker.Change(() => BeginTurnLocked(change, changes, cancellationToken)) is { } refusal)
			return refusal;

		// A part that was cut off its step, and a group that lost all it had in a history, leave the lanes of the others to them.
		run.ReleaseLanes(except: playback.Part.Lists);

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
		else if (change.ChecksContent && playback.FindTouch(change) is { } touch)
		{
			// The entry was asked before the other change came, and would write over it now.
			return Refuse(touch);
		}

		tracker.Timeline.BeginTurn(playback, change, changes);
		return null;
	}

	private UndoResult Refuse(string? reason) => new(UndoOutcome.Refused, Description, reason);

	private UndoResult Fail(Exception exception) =>
		new(UndoOutcome.Failed, Description, tracker.Host.ReadMessage(exception)) { Exception = exception };

	/// <summary>Reports a step that is half applied, although the last entry did no more than stop.</summary>
	private UndoResult FailHalfway(string? reason, Exception? exception) =>
		Fail(new InvalidOperationException($"An entry stopped after an earlier child of '{Description}' had changed state: {reason}", exception));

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
		foreach (UndoStepList list in change.Lists)
		{
			if (!_missing.TryGetValue(list, out UndoPlaceSet? places))
				_missing.Add(list, places = new UndoPlaceSet());

			places.Add(change.Places);
		}
	}

	/// <summary>
	/// Whether the run leaves another change of the same place out that would have run before this one. An undo would
	/// then write over what that change left, and a redo would make a state from which no undo leads back. Only an
	/// entry whose checks compare the content finds that out itself.
	/// </summary>
	private bool IsAtMissing(UndoChange change) =>
		change.Lists.Any(list => _missing.TryGetValue(list, out UndoPlaceSet? places) && places.Overlaps(change.Places));

	private string? Explain(UndoChange change, UndoReadiness readiness) =>
		playback.Part.IsGroup ? $"{change.Description}: {readiness.Reason}" : readiness.Reason;
}
