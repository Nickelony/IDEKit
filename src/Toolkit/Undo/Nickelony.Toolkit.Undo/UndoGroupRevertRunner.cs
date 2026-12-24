namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Closes a group and undoes what it collected, which no list holds yet, instead of committing it.
/// </summary>
/// <remarks>
/// <para>
/// The run waits for the histories that the group touched when it closed, as the undo of a step that spans them does.
/// </para>
/// <para>
/// The group keeps its places until the revert ends, so a barrier or a clear can drop entries of it until the run holds the
/// histories.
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
			_caller = tracker.FindFlow().With([Content]);

			touched =
			[
				.. Content.Changes.SelectMany(change => change.Lists).Distinct().Select(list => list.History),
			];
		}

		UndoResult result = await RunAsync(touched, cancellationToken).ConfigureAwait(true);
		_changes.Complete(tracker);

		return Answer(result);
	}

	/// <summary>
	/// Says what the revert did, once nothing can leave the group any more. Only this method knows of the changes that left it
	/// for good, so no way through the revert reports an action as gone that left something.
	/// </summary>
	private UndoResult Answer(UndoResult result)
	{
		if (Content.Loss is not { } loss)
			return result;

		string name = $"\"{group.Description}\"";

		return result.Outcome switch
		{
			UndoOutcome.Applied => new UndoResult(
				UndoOutcome.Incomplete,
				group.Description,
				$"Part of {name} could not be taken back, because {loss.Cause}, "
					+ (loss.IsWrittenOver ? "which wrote over that part. " : "so the document still holds that part. ")
					+ "The rest was taken back."
			),
			UndoOutcome.NothingToApply => new UndoResult(
				UndoOutcome.Incomplete,
				group.Description,
				$"{name} could not be taken back, because {loss.Cause}, "
					+ (loss.IsWrittenOver ? "which wrote over its changes." : "so the document still holds its changes.")
			),
			UndoOutcome.Failed => result,

			// The group commits what it still holds, which a drop during the run can have emptied, so the message claims no part that stays
			// undoable.
			_ => result with
			{
				Message = $"{result.Message} Some or all of {name} "
					+ (loss.IsWrittenOver ? "was written over" : "stays in the document")
					+ $" with no step to undo, because {loss.Cause}.",
			},
		};
	}

	private async ValueTask<UndoResult> RunAsync(UndoHistory[] histories, CancellationToken cancellationToken)
	{
		UndoRun run = new(tracker, _caller);

		try
		{
			if (await run.TakeLanesAsync(new UndoLaneRequest(run, histories, findAll: null, begin: null, cancellationToken)).ConfigureAwait(true) is { } refusal)
				return Commit(UndoOutcome.Refused, refusal);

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
			return refusal;
		}

		_playback = playback;
		Timeline.Begin(playback);

		return null;
	}

	private async ValueTask<UndoResult> PlayAsync(UndoRun run, UndoPlayback playback, CancellationToken cancellationToken)
	{
		UndoResult result = await new UndoStepRunner(tracker, run, playback, () => RefuseLocked(playback), requestedBy: null)
			.RunAsync(cancellationToken)
			.ConfigureAwait(true);

		tracker.Change(() => Timeline.EndRevert(playback, result.Outcome, _changes));

		return result;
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
				+ (blocking is null ? string.Empty : $"{blocking.ExplainWay(playback.Part, from: null)} ")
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
		return new UndoResult(outcome, group.Description, message);
	}

	/// <summary>Creates the result of a revert that found no entry in the group.</summary>
	/// <remarks>What a playback records belongs to the running entry, so the group of a run takes back nothing of its own.</remarks>
	private UndoResult Empty() => group.ActiveRun is null
		? new UndoResult(UndoOutcome.NothingToApply, group.Description, "The group collected no entry.")
		: new UndoResult(UndoOutcome.Refused, group.Description, "The group opened inside an undo or a redo, whose entry owns what it recorded.");
}
