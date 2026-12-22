namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Closes a group and undoes what it collected, which no list holds yet, instead of committing it.
/// </summary>
/// <remarks>
/// <para>
/// The run takes the lanes of the histories that the group touched when it closed, in the order of their creation, so the
/// revert cannot wait for a run that waits for it. The entries run without a token, because a group half reverted is worse
/// than one reverted.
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
			touched = tracker.CloseLocked(group);

			if (touched.Length == 0)
				Timeline.Close(Content, _changes);
		}

		UndoResult result =
			touched.Length == 0 ? Empty()
			: cancellationToken.IsCancellationRequested ? Commit(touched, UndoOutcome.Canceled, "The operation was canceled.")
			: await RunAsync(touched).ConfigureAwait(true);

		_changes.Complete(tracker);

		return result.Outcome is UndoOutcome.Refused or UndoOutcome.Canceled ? NameDropped(result) : result;
	}

	private async ValueTask<UndoResult> RunAsync(UndoHistory[] histories)
	{
		UndoRun run = new(tracker, _changes);

		if (run.WouldWaitForItself(histories))
			return Commit(histories, UndoOutcome.Refused, UndoRun.ReentryMessage);

		tracker.MarkRun(run);

		UndoNode? node = null;

		try
		{
			await run.TakeLanesAsync(histories, CancellationToken.None).ConfigureAwait(true);

			UndoStep? blocking;
			bool isRefused;

			lock (tracker.Gate)
			{
				run.BeginLocked(histories);

				// The group had entries when it closed, so only a barrier or a clear emptied it, and the document keeps what they did.
				if (Content.Changes.Count == 0)
				{
					Timeline.Close(Content, _changes);
					return Incomplete(anyTakenBack: false);
				}

				node = Content.ToNode();
				blocking = tracker.FindBlockingStepLocked(node, whole: Content);

				// A change that waits for another run would land over the revert.
				isRefused = blocking is not null || tracker.Operations.Touches(node);
				Content.IsReverting = !isRefused;
			}

			if (isRefused)
			{
				string message =
					$"Another change reached the history after \"{group.Description}\" began, so taking it back would undo over that change. "
					+ "Nothing was taken back, and the group commits as its disposal would.";

				return Refuse(message) with { BlockingStep = blocking };
			}

			UndoStepRunner playback = new(tracker, node, redo: false);
			UndoReadiness readiness = await playback.CheckAsync(CancellationToken.None).ConfigureAwait(true);

			if (readiness.Kind != UndoReadinessKind.Ready)
				return Refuse(readiness.Reason);

			await playback.RunAsync(CancellationToken.None).ConfigureAwait(true);

			// The point is lost while the run holds the histories, so a save that waits for the run to end stays.
			lock (tracker.Gate)
				Timeline.Revert(Content, node, _changes);

			return Content.DropCause is null
				? new UndoResult(UndoOutcome.Applied, group.Description, Message: null)
				: Incomplete(anyTakenBack: true);
		}
		catch (UndoRefusedException refused)
		{
			// An entry that refuses before any child of the group changed state leaves the group whole, as a refused undo does.
			return Refuse(refused.Readiness.Reason);
		}
		catch (Exception exception)
		{
			lock (tracker.Gate)
			{
				// The state that the entries left cannot be trusted, as after a failed undo, so the barrier drops them from the group.
				Timeline.Settle(Content, _changes);

				if (node is not null)
					run.BarLocked(node, "revert");

				Timeline.Close(Content, _changes);
			}

			return new UndoResult(UndoOutcome.Failed, group.Description, exception.Message) { Exception = exception };
		}
		finally
		{
			run.End();
		}

		UndoResult Refuse(string? message)
		{
			lock (tracker.Gate)
				Timeline.Settle(Content, _changes);

			return Commit(histories, UndoOutcome.Refused, message);
		}
	}

	/// <summary>
	/// Commits the group without running its entries, as its disposal would, so the user can still undo what it holds.
	/// </summary>
	/// <remarks>
	/// The commit waits for the runs on the histories, this one included, and the group stays open for the rules until then, so
	/// a barrier that lands first drops its entries as it drops those of an open group.
	/// </remarks>
	private UndoResult Commit(UndoHistory[] histories, UndoOutcome outcome, string? message)
	{
		tracker.CommitGroup(group, histories);
		return new UndoResult(outcome, group.Description, message);
	}

	/// <summary>Creates the result of a revert that found no entry in the group.</summary>
	private UndoResult Empty()
	{
		// What a playback records belongs to the running entry, so the group of a run takes back nothing of its own.
		if (group.IsBoundToRun)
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
		string? cause;

		lock (tracker.Gate)
			cause = Content.DropCause;

		// The group keeps what it still holds, but a barrier or a clear already dropped the rest, which no step can undo. A drop that the run
		// flushed as it ended can have taken every entry, so the message claims no part that stays undoable.
		if (cause is null)
			return result;

		string dropped = $"Some or all of \"{group.Description}\" stays in the document with no step to undo, because {cause}.";
		return result with { Message = result.Message is { } message ? $"{message} {dropped}" : dropped };
	}
}
