namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Checks and runs the entries of one step in one direction, and says how that ended.
/// </summary>
/// <remarks>
/// <para>
/// The changes undo in reverse order and redo in the order they were made. The check asks each entry in the order in which
/// they would run and stops at the first obsolete answer; otherwise, the first blocked answer decides.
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

	/// <summary>Whether an entry answered that it can never run again.</summary>
	internal bool IsObsolete { get; private set; }

	/// <summary>Whether every entry that was undone can be done again.</summary>
	internal bool CanRedo { get; private set; } = true;

	private string Description => playback.Part.Description;

	internal async ValueTask<UndoResult> RunAsync(CancellationToken cancellationToken)
	{
		bool isChanged = false;

		try
		{
			UndoReadiness readiness = await CheckAsync(cancellationToken).ConfigureAwait(true);

			if (readiness.Kind != UndoReadinessKind.Ready)
				return Refuse(readiness);

			foreach (UndoChange change in _changes)
			{
				if (await TurnAsync(change, isChanged ? CancellationToken.None : cancellationToken).ConfigureAwait(true) is { } refusal)
					return refusal;

				isChanged = true;
			}

			return new UndoResult(UndoOutcome.Applied, Description, Message: null);
		}
		catch (UndoRefusedException refused) when (!isChanged)
		{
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

	private async ValueTask<UndoReadiness> CheckAsync(CancellationToken cancellationToken)
	{
		UndoReadiness? blocked = null;

		foreach (UndoChange change in _changes)
		{
			IUndoEntry entry = change.Entry;

			UndoReadiness readiness = await UndoEntryInvoker
				.InvokeAsync(
					tracker,
					run,
					change,
					() => playback.IsRedo ? entry.CheckRedoAsync(cancellationToken) : entry.CheckUndoAsync(cancellationToken)
				)
				.ConfigureAwait(true);

			if (readiness.Kind == UndoReadinessKind.Obsolete)
				return Describe(change, readiness);

			if (readiness.Kind == UndoReadinessKind.Blocked && blocked is null)
				blocked = Describe(change, readiness);
		}

		return blocked ?? UndoReadiness.Ready;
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

				// An entry that cannot answer has no way back that anybody could rely on.
				if (!playback.IsRedo)
					CanRedo &= CallbackContainment.RunOrDefault(() => change.Entry.CanRedo, fallbackValue: false, tracker.Host.ReportFault);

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

	private UndoResult Refuse(UndoReadiness readiness)
	{
		IsObsolete = readiness.Kind == UndoReadinessKind.Obsolete;
		return new UndoResult(UndoOutcome.Refused, Description, readiness.Reason);
	}

	private UndoResult Cancel() => new(UndoOutcome.Canceled, Description, "The operation was canceled.");

	private UndoReadiness Describe(UndoChange change, UndoReadiness readiness) =>
		playback.Part.IsGroup ? readiness with { Reason = $"{change.Description}: {readiness.Reason}" } : readiness;
}
