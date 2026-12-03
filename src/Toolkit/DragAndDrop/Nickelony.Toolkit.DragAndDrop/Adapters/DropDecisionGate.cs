using System.Collections;

namespace Nickelony.Toolkit.DragAndDrop.Adapters;

/// <summary>
/// Asks a policy once for each place, shows the hint while a deferred answer runs and drops the answer
/// when the place changes.
/// </summary>
/// <param name="options">The texts that the gate gives a refusal of its own.</param>
/// <param name="reportFault">
/// Receives each failure the gate contained, or <see langword="null"/> to drop the failures.
/// </param>
/// <param name="answered">
/// Called on the thread of the coordinator when a deferred answer arrived for the place that is current.
/// </param>
/// <param name="cancellationToken">
/// A token that can cancel the deferred work in flight; it ends with the coordinator.
/// </param>
/// <remarks>
/// A place is the position, the keys held down, the session and the place in a list. The gate keeps
/// the decision of the current place, so the pointer resting on it does not ask the policy again or start
/// slow work again. The members belong to the UI thread.
/// </remarks>
internal sealed class DropDecisionGate(
	DragOptions options,
	Action<Exception>? reportFault,
	Action<DropDecision> answered,
	CancellationToken cancellationToken
)
{
	private DecisionEntry? _current;

	/// <summary>Looks up the decision that stands for a place the policy was asked about.</summary>
	/// <param name="key">The place of the pointer event.</param>
	/// <param name="decision">
	/// The decision when the call returns <see langword="true"/>; for deferred work, the pending decision
	/// or the answer.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the key is the key of the current place; a different key cancels the deferred work
	/// of the current place and returns <see langword="false"/>.
	/// </returns>
	internal bool TryGetCurrent(in DecisionKey key, out DropDecision decision)
	{
		decision = DropDecision.Reject();

		if (_current is not { } entry)
			return false;

		if (entry.Key.Equals(key))
		{
			decision = entry.Decision;
			return true;
		}

		Cancel();
		return false;
	}

	/// <summary>Asks the policy for a place it was not asked about yet.</summary>
	/// <param name="key">The place of the pointer event.</param>
	/// <param name="request">The request that the policy sees.</param>
	/// <param name="policy">The policy.</param>
	/// <returns>
	/// The decision, or, for a deferred answer, the pending decision that refuses the drop until the answer arrives.
	/// </returns>
	internal DropDecision Ask(in DecisionKey key, DropRequest request, IDropPolicy policy)
	{
		DropDecision decision;

		try
		{
			decision = policy.Decide(request);
		}
		catch (Exception exception)
		{
			FaultContainment.Report(reportFault, exception);
			return Remember(key, DropDecision.Reject(options.CheckFailedText));
		}

		if (decision.ResolveAsync is { } resolveAsync)
			return StartPending(key, decision, resolveAsync, allowedEffects: request.AllowedEffects);

		if (decision.IsAccepted && (decision.Effect & request.AllowedEffects) != decision.Effect)
			return Remember(key, DropDecision.Reject(options.EffectNotAllowedText));

		return Remember(key, decision);
	}

	/// <summary>
	/// Forgets the current place and cancels the deferred work in flight, so a late answer changes nothing.
	/// </summary>
	internal void Cancel()
	{
		if (_current is not { } entry)
			return;

		_current = null;

		try
		{
			entry.Cancellation?.Cancel();
		}
		catch (ObjectDisposedException)
		{
			// The work finished and released its token first, so there is nothing left to cancel.
		}
	}

	private DropDecision Remember(in DecisionKey key, DropDecision decision)
	{
		_current = new DecisionEntry(key, cancellation: null) { Decision = decision };
		return decision;
	}

	private DropDecision StartPending(
		in DecisionKey key,
		DropDecision decision,
		Func<CancellationToken, Task<DropDecision>> resolveAsync,
		TransferEffects allowedEffects
	)
	{
		var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task<DropDecision> work;

		try
		{
			work = resolveAsync(cancellation.Token);
		}
		catch (Exception exception)
		{
			cancellation.Dispose();
			FaultContainment.Report(reportFault, exception);

			return Remember(key, DropDecision.Reject(options.CheckFailedText));
		}

		DecisionEntry entry = new(key, cancellation) { Decision = decision };

		_current = entry;
		_ = ResolvePendingAsync(entry, cancellation, work, allowedEffects);

		// Work that finished at once has already replaced the pending decision.
		return entry.Decision;
	}

	// The answer shows only while the pointer is still at the place it was asked for: a pointer that moved on or left cancels the work,
	// and an answer that arrives anyway changes nothing.
	private async Task ResolvePendingAsync(
		DecisionEntry entry,
		CancellationTokenSource cancellation,
		Task<DropDecision> work,
		TransferEffects allowedEffects
	)
	{
		DropDecision answer;

		try
		{
			answer = await work.ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception exception)
		{
			FaultContainment.Report(reportFault, exception);
			answer = DropDecision.Reject(options.CheckFailedText);
		}
		finally
		{
			cancellation.Dispose();
		}

		if (_current != entry)
			return;

		if (answer.IsPending)
			answer = DropDecision.Reject(options.DeferredAgainText);
		else if (answer.IsAccepted && (answer.Effect & allowedEffects) != answer.Effect)
			answer = DropDecision.Reject(options.EffectNotAllowedText);

		entry.Decision = answer;
		answered(answer);
	}

	/// <summary>
	/// What identifies a place for the gate: the position, the keys held down, the session and the place in a list.
	/// </summary>
	/// <param name="Position">Where the drop lands.</param>
	/// <param name="Modifiers">The modifier keys held down.</param>
	/// <param name="AllowedEffects">The effects that the operating system allows.</param>
	/// <param name="Session">
	/// The session of the drag, or <see langword="null"/> for a drag from outside the hub.
	/// </param>
	/// <param name="TargetList">
	/// The list that receives the items, compared by reference, or <see langword="null"/>.
	/// </param>
	/// <param name="InsertIndex">The insertion index, or -1.</param>
	internal readonly record struct DecisionKey(
		DropPosition Position,
		InputModifiers Modifiers,
		TransferEffects AllowedEffects,
		DragSession? Session,
		IList? TargetList,
		int InsertIndex
	);

	private sealed class DecisionEntry(DecisionKey key, CancellationTokenSource? cancellation)
	{
		internal DecisionKey Key { get; } = key;

		/// <summary>
		/// The work in flight of a deferred decision, or <see langword="null"/> for a decision that was final at once.
		/// </summary>
		internal CancellationTokenSource? Cancellation { get; } = cancellation;

		/// <summary>
		/// The decision that stands for the place: the pending one until the answer of deferred work arrives,
		/// then the answer.
		/// </summary>
		internal required DropDecision Decision { get; set; }
	}
}
