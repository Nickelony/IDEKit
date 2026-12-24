namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Checks and runs the entries of one step in one direction, and says how that ended.
/// </summary>
/// <remarks>
/// <para>
/// The changes undo in reverse order and redo in the order they were made. The check asks each entry in the order in which
/// they would run. The first obsolete answer decides, or else the first blocked one.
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
/// <param name="requestedBy">Whose undo or redo it is, which the steps that the entries write over report.</param>
internal sealed class UndoStepRunner(
	UndoTracker tracker,
	UndoRun run,
	UndoPlayback playback,
	Func<UndoResult?> refuseLocked,
	string? requestedBy
)
{
	private readonly UndoChange[] _changes = playback.IsRedo ? [.. playback.Part.Changes] : [.. playback.Part.Changes.Reverse()];

	/// <summary>
	/// The changes whose entries answered that they can never run again, so something else put an end to what they did.
	/// </summary>
	internal IReadOnlyCollection<UndoChange> Obsolete => _obsolete;

	/// <summary>Whether every entry that was undone can be done again.</summary>
	internal bool CanRedo { get; private set; } = true;

	private readonly List<UndoChange> _obsolete = [];

	private string Description => playback.Part.Description;

	internal async ValueTask<UndoResult> RunAsync(CancellationToken cancellationToken)
	{
		bool isChanged = false;
		UndoChange? turning = null;

		try
		{
			UndoReadiness readiness = await CheckAsync(cancellationToken).ConfigureAwait(true);

			if (readiness.Kind != UndoReadinessKind.Ready)
				return Refuse(readiness);

			foreach (UndoChange change in _changes)
			{
				turning = change;

				if (await TurnAsync(change, isChanged ? CancellationToken.None : cancellationToken).ConfigureAwait(true) is { } refusal)
					return refusal;

				isChanged = true;
			}

			return new UndoResult(UndoOutcome.Applied, Description, Message: null);
		}
		catch (UndoRefusedException refused) when (!isChanged)
		{
			if (refused.Readiness.Kind == UndoReadinessKind.Obsolete && turning is not null)
				_obsolete.Add(turning);

			return Refuse(refused.Readiness);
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

	/// <summary>Asks every entry whether it can run, so the history also knows which ones never can again.</summary>
	private async ValueTask<UndoReadiness> CheckAsync(CancellationToken cancellationToken)
	{
		UndoReadiness? blocked = null;
		UndoReadiness? obsolete = null;

		foreach (UndoChange change in _changes)
		{
			UndoReadiness readiness = await AskAsync(change, cancellationToken).ConfigureAwait(true);

			if (readiness.Kind == UndoReadinessKind.Obsolete)
			{
				_obsolete.Add(change);
				obsolete ??= Describe(change, readiness);
			}
			else if (readiness.Kind == UndoReadinessKind.Blocked)
				blocked ??= Describe(change, readiness);
		}

		return obsolete ?? blocked ?? UndoReadiness.Ready;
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
		UndoChangeSet changes = new() { RequestedBy = requestedBy };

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

	private UndoResult Refuse(UndoReadiness readiness) => new(UndoOutcome.Refused, Description, readiness.Reason);

	private UndoResult Cancel() => new(UndoOutcome.Canceled, Description, "The operation was canceled.");

	private UndoReadiness Describe(UndoChange change, UndoReadiness readiness) =>
		playback.Part.IsGroup ? readiness with { Reason = $"{change.Description}: {readiness.Reason}" } : readiness;
}
