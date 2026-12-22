namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Runs one undo or redo of a history: it takes the lanes, asks the rules and the entries, runs the step and moves it to
/// the opposite list.
/// </summary>
/// <remarks>
/// Once the run holds every history of the step, it confirms that the call still chooses the step and that nothing lies in
/// its way, and only then checks the entries. An entry that fails after it changed state, a check that throws, and a child
/// that throws after an earlier child changed state each end the run as a failure with a barrier.
/// </remarks>
internal sealed class UndoRunner(UndoTracker tracker, UndoRunRequest request, UndoChangeSet changes)
{
	private readonly UndoRun _run = new(tracker, changes);

	private UndoNode? _node;

	private bool IsRedo => request.IsRedo;

	private string Verb => IsRedo ? "redone" : "undone";

	private UndoTimeline Timeline => tracker.Timeline;

	internal async ValueTask<UndoResult> RunAsync(CancellationToken cancellationToken)
	{
		// The flow of a run that holds the history is the flow of its entries, so the call would wait for the lane of a run that waits for it.
		if (_run.WouldWaitForItself([request.History]))
			return Reentry();

		tracker.MarkRun(_run);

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
			_run.End(_node);
		}
	}

	/// <summary>Takes the lanes of the step that the call chooses, and marks the step as running.</summary>
	/// <returns>Why the step does not run, or <see langword="null"/> when it is ready for its checks.</returns>
	private async ValueTask<UndoResult?> AcquireAsync(CancellationToken cancellationToken)
	{
		while (true)
		{
			UndoNode? node;

			await _run.TakeLanesAsync([request.History], cancellationToken).ConfigureAwait(true);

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
			_run.ReleaseLanes();

			// A step that covers a history of a run of this flow would wait for the lane of that run, which waits for this call.
			if (_run.WouldWaitForItself(node.Histories))
				return Reentry();

			await _run.TakeLanesAsync(node.Histories, cancellationToken).ConfigureAwait(true);

			lock (tracker.Gate)
			{
				if (request.ChooseLocked() == node)
					return StartLocked(node);
			}

			_run.ReleaseLanes();
		}
	}

	private UndoResult? StartLocked(UndoNode node)
	{
		if (RefuseLocked(node) is { } refusal)
			return refusal;

		_node = node;

		_run.BeginLocked(node.Histories);
		Timeline.BeginRun(node);

		return null;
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

		return tracker.Operations.Touches(part)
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

		return new UndoResult(UndoOutcome.Refused, node?.Description, UndoRun.ReentryMessage) { Step = StepOf(node) };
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

		lock (tracker.Gate)
		{
			_node = Timeline.Cut(whole, request.History.List, changes);
			_run.NarrowLocked(request.History);
		}

		_run.ReleaseLanes();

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
			_run.BarLocked(node, IsRedo ? "redo" : "undo");
		}

		return new UndoResult(UndoOutcome.Failed, node.Description, exception.Message) { Step = StepOf(node), Exception = exception };
	}

	/// <summary>The step as the history that received the call shows it.</summary>
	private UndoStep? StepOf(UndoNode? node) => node?.StepIn(request.History.List);

	private UndoResult Refused(UndoNode node, string? message) => new(UndoOutcome.Refused, node.Description, message) { Step = StepOf(node) };

	private UndoResult Canceled() => new(UndoOutcome.Canceled, _node?.Description, "The operation was canceled.") { Step = StepOf(_node) };
}
