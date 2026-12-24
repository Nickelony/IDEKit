namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Runs one undo or redo of a history: it waits for its histories, asks the rules, runs the step and moves it to the
/// opposite list.
/// </summary>
/// <remarks>
/// The step is the one that is next when the run gets its histories, and that moment is also the one in which it begins.
/// The rules are asked twice, before the entries are checked and right before the first of them runs, because the checks
/// take time in which others record. An entry that fails after it changed state and a child that throws after an earlier
/// child changed state each end the run as a failure with a barrier. A check that throws ends it as a refusal.
/// </remarks>
internal sealed class UndoRunner(UndoTracker tracker, UndoRunRequest request)
{
	private readonly UndoChangeSet _changes = new() { RequestedBy = request.Author?.Name };
	private readonly UndoRun _run = new(tracker, tracker.FindCaller());

	private UndoPlayback? _playback;

	// Why nothing runs, once the run has its histories.
	private UndoResult? _early;

	private bool IsRedo => request.IsRedo;

	private UndoTimeline Timeline => tracker.Timeline;

	internal async ValueTask<UndoResult> RunAsync(CancellationToken cancellationToken)
	{
		try
		{
			UndoLaneRequest lanes = new(
				_run,
				[request.History],
				() => request.ChooseLocked()?.Histories ?? [request.History],
				BeginLocked,
				cancellationToken
			);

			if (await _run.TakeLanesAsync(lanes).ConfigureAwait(true) is { } refusal)
				return Complete(Reentry(refusal));

			if (_early is { } early)
				return Complete(early);

			if (_playback is not { Step: { } node } playback)
				throw new InvalidOperationException("The run holds its histories without a step.");

			UndoStep? step = StepOf(node);
			UndoStepRunner runner = new(tracker, _run, playback, () => RefuseLocked(playback));
			UndoResult result = await runner.RunAsync(cancellationToken).ConfigureAwait(true);

			UndoResult ended = tracker.Change(() => EndLocked(runner, playback, runner.ReviewLocked(result)));

			return Complete(ended with { Step = step });
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return Complete(new UndoResult(UndoOutcome.Canceled, Description: null, "The operation was canceled."));
		}
		finally
		{
			// No await comes between the change of the lists and this, so no other work of the thread finds the change before its events.
			_run.End();
			_changes.Complete(tracker);
		}
	}

	/// <summary>
	/// Lets the changes report the result, so everybody hears of it right after what the run changed and before what others
	/// change next.
	/// </summary>
	private UndoResult Complete(UndoResult result)
	{
		if (result.Step is { } step)
		{
			lock (tracker.Gate)
				Timeline.NoteRun(step, isRefusedUndo: !IsRedo && result.Outcome == UndoOutcome.Refused);
		}

		_changes.CompletedRun = new RunCompletedEventArgs(request.History, IsRedo, result);
		return result;
	}

	/// <summary>Chooses the step in the moment in which the run gets its histories, and marks the step as running.</summary>
	private void BeginLocked()
	{
		if (request.ChooseLocked() is not { } node)
		{
			_early = NothingToApplyLocked();
			return;
		}

		UndoNode part = request.IsHereOnly && node.IsSpanning ? node.PartOn([request.History.List]) : node;
		_early = RefuseCall(node) ?? RefuseLocked(node, part);

		if (_early is not null)
			return;

		_playback = new UndoPlayback(_run, part, IsRedo) { Step = node, RequestedBy = request.Author?.Name };
		Timeline.Begin(_playback);
	}

	/// <summary>Refuses a call that asks for something that the step does not allow, whatever others do.</summary>
	private UndoResult? RefuseCall(UndoNode node)
	{
		if (request.Author is { } author && node.Authors.Count > 1)
		{
			string others = UndoStep.NameAuthors(node.Authors.Where(other => other != author.Name));
			return Refused(node, $"'{node.Description}' was made together with {others}, so only an undo or a redo for all authors runs it.") with { IsPermanent = true };
		}

		if (!request.IsHereOnly || !node.IsSpanning)
			return null;

		// A change on several histories ties them together, so the part of this history is the set of histories that it belongs to.
		return !node.IsGroup || node.Partition().First(set => set.Contains(request.History.List)).Length > 1
			? Refused(node, $"'{node.Description}' is one change across several histories, so it cannot be cut.") with { IsPermanent = true }
			: null;
	}

	/// <summary>Asks the rules whether a step, or the part of it that the call wants, may run now.</summary>
	private UndoResult? RefuseLocked(UndoNode node, UndoNode part)
	{
		// What lies over such a step can go, and the step still does not run.
		if (part.ForgottenIn is { } forgetful)
			return Refused(node, ExplainForgotten(node, forgetful)) with { IsPermanent = true };

		if (Timeline.FindBlockingStep(part, _run.Caller, whole: node) is { } blocking)
		{
			UndoResult refusal = Refused(node, blocking.ExplainWay(node, request.History)) with { BlockingStep = blocking };

			return blocking.Node is { ForgottenIn: { } there } over
				? refusal with { Message = $"{refusal.Message} {ExplainForgotten(over, there)}", IsPermanent = true }
				: refusal;
		}

		if ((node.IsDone ? node.Pin?.IfDone : node.Pin?.IfUndone) is not null)
			return Refused(node, $"'{node.Description}' left the history while its entries were asked.");

		return null;
	}

	/// <summary>Says why a step under a forgotten one cannot be undone, for the user who asked for it.</summary>
	private string ExplainForgotten(UndoNode node, UndoHistory forgetful) =>
		$"'{node.Description}' cannot be undone, because it would write over a later change"
			+ $"{UndoStep.NameHistory(forgetful, from: request.History)} that has no step any more.";

	/// <summary>Asks the rules again for a run, whose step is the part alone once the part was cut off.</summary>
	private UndoResult? RefuseLocked(UndoPlayback playback) => playback.Step is { } step ? RefuseLocked(step, playback.Part) : null;

	/// <summary>Refuses a call from inside a run that would wait for a lane, which names the step that it would move.</summary>
	private UndoResult Reentry(string message)
	{
		UndoNode? node;

		lock (tracker.Gate)
			node = request.ChooseLocked();

		return new UndoResult(UndoOutcome.Refused, node?.Description, message) { Step = StepOf(node) };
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

	/// <summary>Does to the lists what the entries of a run came to.</summary>
	/// <returns>The result of the run.</returns>
	private UndoResult EndLocked(UndoStepRunner runner, UndoPlayback playback, UndoResult result)
	{
		switch (result.Outcome)
		{
			case UndoOutcome.Applied:
				Timeline.Move(playback, runner.Gone, runner.CanRedo, _changes);
				return FindPartThatStays(runner, playback) is { } part ? Incomplete(result, part) : result;

			case UndoOutcome.Failed:
				Timeline.Fail(playback, _changes);
				return result;

			default:
				if (runner.IsAllGone)
					Timeline.Drop(playback, _changes);
				else
					Timeline.Abandon(playback, _changes);

				return result;
		}
	}

	/// <summary>
	/// Names what the run left as it was: what nothing undoes, as the step says after an undo, and what nothing redoes.
	/// </summary>
	private string? FindPartThatStays(UndoStepRunner runner, UndoPlayback playback) =>
		!IsRedo ? playback.Step?.PartWithoutUndo
		: runner.Gone.Count > 0 ? UndoStep.NameParts(runner.Gone.Select(change => change.Description))
		: null;

	/// <summary>Says that a run left a part of the step as it was, and why when its entries told it.</summary>
	private UndoResult Incomplete(UndoResult result, string part)
	{
		string message = IsRedo
			? $"Part of \"{result.Description}\" could not be done again, because nothing redoes {part}. The rest was done again."
			: $"Part of \"{result.Description}\" could not be taken back, because nothing undoes {part}. The rest was taken back.";

		return result.ToIncomplete(message);
	}

	/// <summary>The step as the history that received the call shows it.</summary>
	private UndoStep? StepOf(UndoNode? node) => node?.StepIn(request.History.List);

	private UndoResult Refused(UndoNode node, string? message) => new(UndoOutcome.Refused, node.Description, message) { Step = StepOf(node) };
}
