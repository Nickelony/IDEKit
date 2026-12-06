namespace Nickelony.Toolkit.DragAndDrop.Adapters;

/// <summary>Turns the pointer over a target into the effect, the indicator and the work of a drop.</summary>
/// <remarks>
/// <para>
/// The coordinator asks the policy once for each place, holds a deferred answer and times the hover.
/// It owns the role of a target and nothing of the role of a source. It refuses a drop on a dragged
/// item or inside one before it asks the policy, which it settles through the <see cref="IDropTargetLayout"/>
/// of the control, and it refuses an effect that the source or the system does not allow. An adapter reads
/// the <see cref="State"/> to draw the indicator, scrolls by its step and ticks the coordinator from its frame timer.
/// </para>
/// <para>
/// The work of an accepted drop starts after the drop callback of the system returned, so a policy that raises a dialog
/// does not do it inside the callback. The members belong to the UI thread.
/// </para>
/// <para>
/// <see cref="Dispose"/> cancels the drops in flight: a drop whose work has not started ends as
/// <see cref="TransferOutcome.Canceled"/> without asking the policy, and the token of a running one is canceled.
/// <see cref="HandleDragOver"/> and <see cref="HandleDrop"/> throw <see cref="ObjectDisposedException"/> after
/// the disposal, and <see cref="Tick"/> does nothing.
/// </para>
/// </remarks>
public sealed class DropTargetCoordinator : IDisposable
{
	private readonly IDropTargetLayout _layout;
	private readonly IDropPolicy? _policy;
	private readonly Action<TransferResult>? _handleTransferred;
	private readonly Action<Exception>? _reportFault;
	private readonly DragOptions _options;
	private readonly CancellationTokenSource _lifetime = new();
	private readonly DropDecisionGate _gate;
	private readonly DropHoverTimer _hover;

	private (DropPosition Position, double AutoScrollStep)? _latest;

	private bool _isDisposed;

	/// <summary>Creates a coordinator for a target.</summary>
	/// <param name="layout">The facts of the layout of the target.</param>
	/// <param name="policy">
	/// What the target accepts, or <see langword="null"/> for a target that accepts no drop.
	/// </param>
	/// <param name="handleTransferred">
	/// Called on the thread of the target with the result of an accepted drop
	/// that brought items in, before the session completes, so the control can select them. It must not throw.
	/// </param>
	/// <param name="options">
	/// The copy and link keys, the hover delay and the texts of a refusal, or <see langword="null"/> to use the
	/// defaults. The policy reads the keys from <see cref="DropRequest.Options"/>.
	/// </param>
	/// <param name="timeProvider">The clock of the hover delay, or <see langword="null"/> for the system clock.</param>
	/// <param name="reportFault">
	/// Receives each failure the coordinator contained, such as a policy that threw. It runs on the thread
	/// of the failure and must not throw. A <see langword="null"/> value drops the failures.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="layout"/> is <see langword="null"/>.</exception>
	public DropTargetCoordinator(
		IDropTargetLayout layout,
		IDropPolicy? policy = null,
		Action<TransferResult>? handleTransferred = null,
		DragOptions? options = null,
		TimeProvider? timeProvider = null,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(layout);

		_layout = layout;
		_policy = policy;
		_handleTransferred = handleTransferred;
		_reportFault = reportFault;

		_options = options ?? DragOptions.Default;

		_gate = new DropDecisionGate(options: _options, reportFault, answered: HandleAnswered, cancellationToken: _lifetime.Token);
		_hover = new DropHoverTimer(timeProvider ?? TimeProvider.System, _options.AutoExpandDelay);
	}

	/// <summary>Raised after <see cref="State"/> changed.</summary>
	public event EventHandler? StateChanged;

	/// <summary>What the pointer is doing over the target during a drag in.</summary>
	public DropState State { get; private set; } = DropState.Idle;

	/// <summary>Reports the pointer over the target during a drag in, and gets the effect a drop would have.</summary>
	/// <param name="request">What the drag carries, where the pointer is and what the control found there.</param>
	/// <returns>
	/// The single effect to hand back to the system; <see cref="TransferEffects.None"/> when a drop would be refused.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// The payload of <paramref name="request"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The coordinator was disposed.</exception>
	public TransferEffects HandleDragOver(in DropTargetRequest request)
	{
		ObjectDisposedException.ThrowIf(_isDisposed, this);
		ArgumentNullException.ThrowIfNull(request.Payload);

		// An answer that completes inside the evaluation has nothing to publish yet; the state built below already carries it.
		_latest = null;

		(DropDecision decision, _) = Evaluate(request);

		_latest = (request.Position, request.AutoScrollStep);

		UpdateHover(request.Position, decision);
		Publish(BuildState(request.Position, decision, request.AutoScrollStep));

		return decision.Effect;
	}

	/// <summary>Reports that the pointer left the target during a drag in.</summary>
	public void HandleDragLeave()
	{
		_gate.Cancel();
		_latest = null;

		_hover.Clear();
		Publish(DropState.Idle);
	}

	/// <summary>Reports a drop on the target.</summary>
	/// <param name="request">What the drag carries, where the pointer is and what the control found there.</param>
	/// <returns>The effect for the system now, and the task of the work that follows the callback.</returns>
	/// <exception cref="ArgumentNullException">
	/// The payload of <paramref name="request"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The coordinator was disposed.</exception>
	public DropResult HandleDrop(in DropTargetRequest request)
	{
		ObjectDisposedException.ThrowIf(_isDisposed, this);
		ArgumentNullException.ThrowIfNull(request.Payload);

		(DropDecision decision, DropRequest? built) = Evaluate(request);

		_gate.Cancel();
		_latest = null;

		_hover.Clear();
		Publish(DropState.Idle);

		if (!decision.IsAccepted || _policy is null)
			return new DropResult(TransferEffects.None, Task.FromResult(TransferResult.Canceled()));

		DragSession? session = request.Payload.Session;

		if (session is not null)
			session.IsHandled = true;

		// The token is read now, because the work starts after a yield and a disposal in between disposes the source.
		return new DropResult(
			decision.Effect,
			RunDropAsync(
				policy: _policy,
				request: built ?? request.ToDropRequest(GetAllowedEffects(request), _options),
				decision,
				session,
				cancellationToken: _lifetime.Token
			)
		);
	}

	/// <summary>
	/// Advances the hover timer; the adapter calls it from the frame timer that also scrolls the target.
	/// </summary>
	public void Tick()
	{
		if (_isDisposed)
			return;

		if (_hover.TryTakeElapsed(out object? key))
			_ = ExpandAsync(key, _lifetime.Token);
	}

	/// <summary>Cancels the drops in flight.</summary>
	/// <remarks>
	/// The call is idempotent. A drop whose work has not started ends as <see cref="TransferOutcome.Canceled"/>
	/// without asking the policy.
	/// </remarks>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_gate.Cancel();

		_lifetime.Cancel();
		_lifetime.Dispose();
	}

	private static TransferEffects GetAllowedEffects(in DropTargetRequest request) =>
		request.Payload.Session is { } session ? request.AllowedEffects & session.AllowedEffects : request.AllowedEffects;

	private (DropDecision Decision, DropRequest? Built) Evaluate(in DropTargetRequest request)
	{
		if (_policy is null)
			return (DropDecision.Reject(_options.NoDropsText), null);

		DragSession? session = request.Payload.Session;

		if (request.IsFromTarget && request.Position.TargetKey is { } target && session is not null && _layout.IsInsideDragged(target, session.Keys))
			return (DropDecision.Reject(_options.DropIntoItselfText), null);

		DropDecisionGate.DecisionKey key = new(
			Position: request.Position,
			Modifiers: request.Modifiers,
			AllowedEffects: request.AllowedEffects,
			session,
			TargetList: request.TargetList,
			InsertIndex: request.InsertIndex
		);

		if (_gate.TryGetCurrent(key, out DropDecision current))
			return (current, null);

		var built = request.ToDropRequest(GetAllowedEffects(request), _options);
		return (_gate.Ask(key, built, _policy), built);
	}

	// A deferred answer shows only while the pointer is still at the place it was asked for.
	private void HandleAnswered(DropDecision answer)
	{
		if (_latest is { } latest)
			Publish(BuildState(latest.Position, answer, latest.AutoScrollStep));
	}

	private DropState BuildState(in DropPosition position, DropDecision decision, double autoScrollStep)
	{
		DropState feedback = new()
		{
			IsOver = true,
			IsAccepted = decision.IsAccepted,
			Effect = decision.Effect,
			Hint = decision.IsAccepted || decision.IsPending ? decision.Hint : decision.Reason,
			AutoScrollStep = autoScrollStep,
		};

		if (!decision.IsAccepted)
			return feedback;

		if (position.IsRoot)
			return feedback with { Indicator = DropIndicatorKind.Target };

		int index = position.TargetKey is { } key ? _layout.IndexOf(key) : -1;

		if (index < 0)
			return feedback;

		switch (position.Placement)
		{
			case DropPlacementKind.Before:
				return feedback with { Indicator = DropIndicatorKind.Line, IndicatorIndex = index, IndicatorLevel = position.Level };

			case DropPlacementKind.After:
				// The line sits below the last item of the target's subtree, which is the item of the target itself unless it is expanded.
				return feedback with
				{
					Indicator = DropIndicatorKind.Line,
					IndicatorIndex = index + _layout.GetSubtreeCount(index) - 1,
					IsIndicatorBelow = true,
					IndicatorLevel = position.Level,
				};

			case DropPlacementKind.FirstChild:
				return feedback with
				{
					Indicator = DropIndicatorKind.Line,
					IndicatorIndex = index,
					IsIndicatorBelow = true,
					IndicatorLevel = position.Level,
				};

			default:
				int count = _layout.GetSubtreeCount(index);

				return feedback with
				{
					Indicator = count > 1 ? DropIndicatorKind.Subtree : DropIndicatorKind.Item,
					IndicatorIndex = index,
					IndicatorCount = count,
					IndicatorLevel = position.Level,
				};
		}
	}

	private void UpdateHover(in DropPosition position, DropDecision decision)
	{
		if (
			decision is { IsAccepted: true, ExpandTarget: true }
			&& position.Placement == DropPlacementKind.Inside
			&& position.TargetKey is { } key
			&& _layout.GetDescriptor(_layout.IndexOf(key)) is { IsExpandable: true, IsExpanded: false }
		)
		{
			_hover.Rest(key);
			return;
		}

		_hover.Clear();
	}

	private async Task ExpandAsync(object key, CancellationToken cancellationToken)
	{
		try
		{
			await _layout.ExpandAsync(key, cancellationToken).ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
			// The expansion was canceled with its owner, so there is nothing to report.
		}
		catch (Exception exception)
		{
			FaultContainment.Report(_reportFault, exception);
		}
	}

	private void Publish(DropState feedback)
	{
		if (feedback == State)
			return;

		State = feedback;
		StateChanged?.Invoke(this, EventArgs.Empty);
	}

	private async Task<TransferResult> RunDropAsync(
		IDropPolicy policy,
		DropRequest request,
		DropDecision decision,
		DragSession? session,
		CancellationToken cancellationToken
	)
	{
		// The system calls the drop handler inside its own message loop, so the work that may raise a dialog resumes after the call returned.
		await Task.Yield();

		TransferResult result;

		if (cancellationToken.IsCancellationRequested)
		{
			// The coordinator was disposed between the callback and the work, so the policy is not asked.
			result = TransferResult.Canceled();
		}
		else
		{
			try
			{
				result = await policy.DropAsync(request, decision, cancellationToken).ConfigureAwait(true);
			}
			catch (OperationCanceledException)
			{
				result = TransferResult.Canceled();
			}
			catch (Exception exception)
			{
				FaultContainment.Report(_reportFault, exception);
				result = TransferResult.Failed(exception.Message, exception);
			}
		}

		// A drop that brought nothing in leaves the selection of the target alone.
		if (result.NewKeys.Count > 0)
			NotifyTransferred(result);

		session?.Complete(result);

		return result;
	}

	private void NotifyTransferred(TransferResult result)
	{
		try
		{
			_handleTransferred?.Invoke(result);
		}
		catch (Exception exception)
		{
			FaultContainment.Report(_reportFault, exception);
		}
	}
}
