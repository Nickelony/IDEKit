namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Runs one undo or redo of a history: it takes the lanes, asks the rules, runs the step and moves it to the opposite
/// list.
/// </summary>
/// <remarks>
/// The rules are asked twice, before the entries are checked and right before the first of them runs, because the checks
/// take time in which others record. An entry that fails after it changed state, a check that throws, and a child that
/// throws after an earlier child changed state each end the run as a failure with a barrier.
/// </remarks>
internal sealed class UndoRunner(UndoTracker tracker, UndoRunRequest request, UndoChangeSet changes)
{
	private readonly UndoRun _run = new(tracker);

	// Read here, because the thread of an entry does not see the groups of the caller.
	private readonly UndoCallContext _caller = tracker.FindCaller();

	private UndoPlayback? _playback;

	private bool IsRedo => request.IsRedo;

	private UndoTimeline Timeline => tracker.Timeline;

	internal async ValueTask<UndoResult> RunAsync(CancellationToken cancellationToken)
	{
		// The flow of a run that holds the history is the flow of its entries, so the call would wait for the lane of a run that waits for it.
		if (_run.WouldWaitForItself([request.History]))
			return Reentry();

		try
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (await AcquireAsync(cancellationToken).ConfigureAwait(true) is { } early)
				return early;

			return _playback is { Step: { } node } playback
				? await PlayAsync(node, playback, cancellationToken).ConfigureAwait(true)
				: throw new InvalidOperationException("The run holds its histories without a step.");
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return new UndoResult(UndoOutcome.Canceled, Description: null, "The operation was canceled.");
		}
		finally
		{
			_run.End();
		}
	}

	/// <summary>Takes the lanes of the step that the call chooses, and marks the step as running.</summary>
	/// <returns>Why the step does not run, or <see langword="null"/> when it is ready for its checks.</returns>
	private async ValueTask<UndoResult?> AcquireAsync(CancellationToken cancellationToken)
	{
		while (true)
		{
			UndoNode? node;

			if (!await _run.TakeLanesAsync([request.History], cancellationToken).ConfigureAwait(true))
				return Reentry(UndoRun.BusyMessage);

			lock (tracker.Gate)
			{
				node = request.ChooseLocked();

				if (node is null)
					return NothingToApplyLocked();

				if (!node.IsSpanning)
					return StartLocked(node);
			}

			// The lanes of a spanning step are taken in the order of the sequence numbers, so the lane of this history goes back first.
			_run.ReleaseLanes(except: []);

			// A step that covers a history of a run of this flow would wait for the lane of that run, which waits for this call.
			if (_run.WouldWaitForItself(node.Histories))
				return Reentry();

			if (!await _run.TakeLanesAsync(node.Histories, cancellationToken).ConfigureAwait(true))
				return Reentry(UndoRun.BusyMessage);

			lock (tracker.Gate)
			{
				if (request.ChooseLocked() == node)
					return StartLocked(node);
			}

			_run.ReleaseLanes(except: []);
		}
	}

	private UndoResult? StartLocked(UndoNode node)
	{
		if (RefuseCall(node) is { } refusal)
			return refusal;

		UndoNode part = request.IsHereOnly && node.IsSpanning ? node.PartOn([request.History.List]) : node;

		if (RefuseLocked(node, part) is { } blocked)
			return blocked;

		_playback = new UndoPlayback(_run, part, IsRedo) { Step = node };
		Timeline.Begin(_playback);

		return null;
	}

	/// <summary>Refuses a call that asks for something that the step does not allow, whatever others do.</summary>
	private UndoResult? RefuseCall(UndoNode node)
	{
		if (request.Author is { } author && node.Authors.Count > 1)
		{
			string others = NamesOf(node.Authors.Where(other => other != author.Name));
			return Refused(node, $"'{node.Description}' was made together with {others}, so only an undo or a redo for all authors runs it.");
		}

		if (!request.IsHereOnly || !node.IsSpanning)
			return null;

		// A change on several histories ties them together, so the part of this history is the set of histories that it belongs to.
		return !node.IsGroup || node.Partition().First(set => set.Contains(request.History.List)).Length > 1
			? Refused(node, $"'{node.Description}' is one change across several histories, so it cannot be cut.")
			: null;
	}

	/// <summary>Asks the rules whether a step, or the part of it that the call wants, may run now.</summary>
	private UndoResult? RefuseLocked(UndoNode node, UndoNode part)
	{
		if (Timeline.FindBlockingStep(part, _caller, whole: node) is { } blocking)
			return Refused(node, Explain(node, blocking)) with { BlockingStep = blocking };

		return (node.IsDone ? node.Pin?.IfDone : node.Pin?.IfUndone) is null
			? null
			: Refused(node, $"'{node.Description}' left the history while its entries were asked.");
	}

	/// <summary>Asks the rules again for a run, whose step is the part alone once the part was cut off.</summary>
	private UndoResult? RefuseLocked(UndoPlayback playback) => playback.Step is { } step ? RefuseLocked(step, playback.Part) : null;

	private string Explain(UndoNode node, UndoStep blocking)
	{
		// A host with one author names none, so its message has none either.
		string by = blocking.Authors is [null] ? string.Empty : $" by {NamesOf(blocking.Authors)}";

		string there =
			blocking.History == request.History ? string.Empty
			: blocking.History.DisplayName is { } name ? $" in '{name}'"
			: " in another history";

		string step = $"'{blocking.Description}'{by}{there}";

		if (blocking.IsInProgress)
			return $"{step} is still going on, so '{node.Description}' cannot be {(IsRedo ? "redone" : "undone")} yet.";

		return blocking.Node switch
		{
			{ IsDone: false } => $"Redo {step} first; '{node.Description}' was made after it.",
			{ } over when !over.LiesOver(node) => $"Undo {step} first; it came after others that came after '{node.Description}'.",
			_ => $"Undo {step} first; it came after '{node.Description}'.",
		};
	}

	private static string NamesOf(IEnumerable<string?> authors) =>
		string.Join(" and ", authors.Select(author => author is null ? "the author without a name" : $"'{author}'"));

	/// <summary>Refuses a call from inside a run that would wait for a lane, which names the step that it would move.</summary>
	private UndoResult Reentry(string message = UndoRun.ReentryMessage)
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

	/// <summary>Runs the entries, and brings the lists to what they came to.</summary>
	private async ValueTask<UndoResult> PlayAsync(UndoNode node, UndoPlayback playback, CancellationToken cancellationToken)
	{
		UndoStep? step = StepOf(node);
		UndoStepRunner runner = new(tracker, _run, playback, () => RefuseLocked(playback), changes);
		UndoResult result = await runner.RunAsync(cancellationToken).ConfigureAwait(true);

		return tracker.Change(() => EndLocked(runner, playback, result)) with { Step = step };
	}

	/// <summary>Does to the lists what the entries of a run came to.</summary>
	/// <returns>The result of the run.</returns>
	private UndoResult EndLocked(UndoStepRunner runner, UndoPlayback playback, UndoResult result)
	{
		bool isObsolete = runner.IsObsolete;

		// What came over the step meanwhile can be the reason, and its undo then brings back what the entry needs.
		if (isObsolete && RefuseLocked(playback) is { } covered)
			(result, isObsolete) = (covered with { Message = $"{result.Message} {covered.Message}" }, false);

		if (result.Outcome == UndoOutcome.Applied)
			Timeline.Move(playback, runner.CanRedo, changes);
		else if (result.Outcome == UndoOutcome.Failed)
			Timeline.Fail(playback, changes);
		else if (isObsolete)
			Timeline.Forget(playback, changes);
		else
			Timeline.Abandon(playback, changes);

		return result;
	}

	/// <summary>The step as the history that received the call shows it.</summary>
	private UndoStep? StepOf(UndoNode? node) => node?.StepIn(request.History.List);

	private UndoResult Refused(UndoNode node, string? message) => new(UndoOutcome.Refused, node.Description, message) { Step = StepOf(node) };
}
