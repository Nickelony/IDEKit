namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Closes a group and undoes what it collected, which no list holds yet, instead of committing it.
/// </summary>
/// <remarks>
/// <para>
/// The run takes the lanes of the histories that the group touched when it closed, in the order of their creation, so the
/// revert cannot wait for a run that waits for it.
/// </para>
/// <para>
/// The group keeps its places until the revert ends, so a barrier or a clear can drop entries of it until the run holds the
/// histories. A revert that runs the rest answers <see cref="UndoOutcome.Incomplete"/>, because the document keeps what the
/// dropped entries did.
/// </para>
/// </remarks>
internal sealed class UndoGroupRevertRunner(UndoTracker tracker, UndoGroup group)
{
	private readonly UndoChangeSet _changes = new();

	private UndoCallContext _caller = UndoCallContext.Outsider;
	private UndoPlayback? _playback;

	private UndoTimeline Timeline => tracker.Timeline;

	private UndoOpenChange Content => group.Content;

	internal async ValueTask<UndoResult> RevertAsync(CancellationToken cancellationToken)
	{
		UndoHistory[] touched;

		lock (tracker.Gate)
		{
			if (group.IsClosed)
				throw new InvalidOperationException($"The group '{group.Description}' was committed or reverted already.");

			// The group stays open for the rules until the revert holds its histories, so a barrier that lands meanwhile still drops its
			// entries; this copy only chooses the lanes, and a closed group never grows past it.
			tracker.CloseLocked(group);
			_caller = tracker.FindCaller();

			touched =
			[
				.. Content.Changes.SelectMany(change => change.Lists).Distinct().OrderBy(list => list.Sequence).Select(list => list.History),
			];
		}

		UndoResult result = await RunAsync(touched, cancellationToken).ConfigureAwait(true);
		_changes.Complete(tracker);

		return result;
	}

	private async ValueTask<UndoResult> RunAsync(UndoHistory[] histories, CancellationToken cancellationToken)
	{
		UndoRun run = new(tracker);

		try
		{
			if (run.WouldWaitForItself(histories))
				return Commit(UndoOutcome.Refused, UndoRun.ReentryMessage);

			if (!await run.TakeLanesAsync(histories, cancellationToken).ConfigureAwait(true))
				return Commit(UndoOutcome.Refused, UndoRun.BusyMessage);

			if (tracker.Change(() => BeginLocked(run)) is { } early)
				return early;

			return _playback is { } playback
				? await PlayAsync(run, playback, cancellationToken).ConfigureAwait(true)
				: throw new InvalidOperationException("The revert holds its histories without a playback.");
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return Commit(UndoOutcome.Canceled, "The operation was canceled.");
		}
		finally
		{
			run.End();
		}
	}

	/// <summary>Marks the entries of the group as running, or commits the group when they may not run.</summary>
	/// <returns>Why nothing runs, or <see langword="null"/> when the entries are ready for their checks.</returns>
	private UndoResult? BeginLocked(UndoRun run)
	{
		if (Content.Changes.Count == 0)
		{
			Timeline.Commit(Content, _changes);
			return Empty();
		}

		UndoPlayback playback = new(run, Content.ToNode(), isRedo: false) { Group = Content };

		if (RefuseLocked(playback) is { } refusal)
		{
			Timeline.Commit(Content, _changes);
			return NameDropped(refusal);
		}

		_playback = playback;
		Timeline.Begin(playback);

		return null;
	}

	private async ValueTask<UndoResult> PlayAsync(UndoRun run, UndoPlayback playback, CancellationToken cancellationToken)
	{
		UndoResult result = await new UndoStepRunner(tracker, run, playback, () => RefuseLocked(playback), _changes)
			.RunAsync(cancellationToken)
			.ConfigureAwait(true);

		tracker.Change(() => Timeline.EndRevert(playback, result.Outcome, _changes));

		return result.Outcome switch
		{
			UndoOutcome.Applied when Content.DropCause is null => result,
			UndoOutcome.Applied => Incomplete(anyTakenBack: true),
			UndoOutcome.Failed => result,
			_ => NameDropped(result),
		};
	}

	private UndoResult? RefuseLocked(UndoPlayback playback)
	{
		UndoStep? blocking = Timeline.FindBlockingStep(playback.Part, _caller, whole: Content);

		if (blocking is null && Content.Pin?.IfDone is null)
			return null;

		return new UndoResult(
			UndoOutcome.Refused,
			group.Description,
			$"Another change reached the history after \"{group.Description}\" began, so taking it back would undo over that change. "
				+ "Nothing was taken back, and the group commits as its disposal would."
		)
		{
			BlockingStep = blocking,
		};
	}

	/// <summary>
	/// Commits the group without running its entries, as its disposal would, so the user can still undo what it holds.
	/// </summary>
	private UndoResult Commit(UndoOutcome outcome, string message)
	{
		tracker.Change(() => Timeline.Commit(Content, _changes));
		return NameDropped(new UndoResult(outcome, group.Description, message));
	}

	/// <summary>Creates the result of a revert that found no entry in the group.</summary>
	private UndoResult Empty()
	{
		// What a playback records belongs to the running entry, so the group of a run takes back nothing of its own.
		if (group.ActiveRun is not null)
			return new UndoResult(UndoOutcome.Refused, group.Description, "The group opened inside an undo or a redo, whose entry owns what it recorded.");

		return Content.DropCause is null
			? new UndoResult(UndoOutcome.NothingToApply, group.Description, "The group collected no entry.")
			: Incomplete(anyTakenBack: false);
	}

	/// <summary>
	/// Creates the result of a revert that a barrier or a clear kept from taking back every change of the group.
	/// </summary>
	/// <param name="anyTakenBack">Whether the revert took back the entries that remained.</param>
	private UndoResult Incomplete(bool anyTakenBack)
	{
		string message = anyTakenBack
			? $"Part of \"{group.Description}\" could not be taken back, because {Content.DropCause}, so the document still holds that part. "
				+ "The rest was taken back."
			: $"\"{group.Description}\" could not be taken back, because {Content.DropCause}, so the document still holds its changes.";

		return new UndoResult(UndoOutcome.Incomplete, group.Description, message);
	}

	/// <summary>Adds to the answer of a group that commits what a barrier or a clear dropped from it.</summary>
	private UndoResult NameDropped(UndoResult result)
	{
		// The group keeps what it still holds, but a barrier or a clear already dropped the rest, which no step can undo. A drop during the run
		// can have taken every entry, so the message claims no part that stays undoable.
		return Content.DropCause is { } cause
			? result with { Message = $"{result.Message} Some or all of \"{group.Description}\" stays in the document with no step to undo, because {cause}." }
			: result;
	}
}
