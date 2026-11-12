namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// Sequences the drag-and-drop of one tree: it turns the selected rows into the session of a drag out, and turns the pointer over the rows
/// into the placement, the decision, the indicator and the work of a drop in.
/// </summary>
/// <typeparam name="TItem">The type of the items of the tree.</typeparam>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
/// <remarks>
/// <para>
/// The coordinator holds no static state: the drag in progress lives in the <see cref="TreeListDragHub"/> it was given, so trees that share
/// a hub exchange items across windows and item types, and trees with their own hub stay apart. The tree refuses a drop on a dragged item
/// or below one before it asks the policy, and refuses an effect that the source or the system does not allow.
/// </para>
/// <para>
/// The work of an accepted drop starts after the drop callback of the system returned, so a policy that raises a dialog
/// does not do it inside the callback. The members belong to the UI thread.
/// </para>
/// </remarks>
public sealed class TreeListDragCoordinator<TItem, TKey> : ITreeListDragCoordinator, IDisposable
	where TKey : notnull
{
	private readonly TreeListController<TItem, TKey> _controller;
	private readonly ITreeListDragSourcePolicy<TItem, TKey>? _source;
	private readonly ITreeListDropPolicy<TItem, TKey>? _drop;
	private readonly TreeListDragCoordinatorOptions _options;
	private readonly TimeProvider _timeProvider;
	private readonly Action<Exception>? _reportFault;
	private readonly CancellationTokenSource _lifetime = new();
	private readonly Guid _sourceId = Guid.NewGuid();

	private bool _isPressed;
	private TreeListDragSession? _session;
	private bool _hasHover;
	private TKey? _hoverKey;
	private long _hoverSince;

	private PendingDecision? _pending;
	private (DropContext Context, double AutoScrollStep)? _latest;

	/// <summary>Creates a coordinator for a tree.</summary>
	/// <param name="controller">The controller of the tree.</param>
	/// <param name="hub">The hub that holds the drag in progress; trees that exchange items share one.</param>
	/// <param name="sourcePolicy">What the tree lets the user drag out, or <see langword="null"/> for a tree that cannot be dragged from.</param>
	/// <param name="dropPolicy">What the tree accepts, or <see langword="null"/> for a tree that accepts no drop.</param>
	/// <param name="options">The coordinator options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="timeProvider">The clock of the auto-expand delay, or <see langword="null"/> for the system clock.</param>
	/// <param name="reportFault">
	/// Receives each failure the coordinator contained, such as a policy that threw. It runs on the thread of the failure and must not throw.
	/// A <see langword="null"/> value drops the failures.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="controller"/> or <paramref name="hub"/> is <see langword="null"/>.</exception>
	public TreeListDragCoordinator(
		TreeListController<TItem, TKey> controller,
		TreeListDragHub hub,
		ITreeListDragSourcePolicy<TItem, TKey>? sourcePolicy = null,
		ITreeListDropPolicy<TItem, TKey>? dropPolicy = null,
		TreeListDragCoordinatorOptions? options = null,
		TimeProvider? timeProvider = null,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(controller);
		ArgumentNullException.ThrowIfNull(hub);

		_controller = controller;
		Hub = hub;

		_source = sourcePolicy;
		_drop = dropPolicy;
		_options = options ?? TreeListDragCoordinatorOptions.Default;
		_timeProvider = timeProvider ?? TimeProvider.System;
		_reportFault = reportFault;
	}

	/// <inheritdoc/>
	public event EventHandler? StateChanged;

	/// <inheritdoc/>
	public TreeListDragHub Hub { get; }

	/// <inheritdoc/>
	public TreeListDragState State { get; private set; } = TreeListDragState.Idle;

	/// <inheritdoc/>
	public void HandlePress(int rowIndex, InputModifiers modifiers)
	{
		_isPressed = true;
		_ = _controller.BeginPress(rowIndex, modifiers);
	}

	/// <inheritdoc/>
	public void HandleRelease(int rowIndex, InputModifiers modifiers)
	{
		if (!_isPressed)
			return;

		_isPressed = false;
		_controller.CompletePress(rowIndex, modifiers);
	}

	/// <inheritdoc/>
	public TreeListDragRequest? StartDrag()
	{
		if (!_isPressed || _source is null)
			return null;

		IReadOnlyList<TreeListRowSnapshot<TItem, TKey>> roots = _controller.GetSelectedRoots();

		if (roots.Count == 0)
			return null;

		IReadOnlyList<TItem> items = [.. roots.Select(root => root.Item)];
		TransferEffects allowed = _source.GetAllowedEffects(items);

		if (allowed == TransferEffects.None)
			return null;

		string label = _source.GetDragLabel(items) ?? (roots.Count == 1 ? roots[0].Descriptor.Label : $"{roots.Count} items");
		IReadOnlyList<string> files = _source.GetFilePaths(items);

		TreeListDragSession session = new(
			sourceId: _sourceId,
			sourceKind: _source.SourceKind,
			itemType: typeof(TItem),
			items: [.. roots.Select(root => (object?)root.Item).OfType<object>()],
			keys: [.. roots.Select(root => (object)root.Key)],
			allowedEffects: allowed,
			label,
			filePaths: files,
			completed: HandleSessionCompleted
		);

		if (!Hub.TryBegin(session))
			return null;

		_session = session;
		_isPressed = false;

		_controller.CancelPress();
		return new TreeListDragRequest(session, DescriptorText: TreeListDragHub.DescribeSession(session).ToText(), FilePaths: files, AllowedEffects: allowed, label);
	}

	/// <inheritdoc/>
	public void HandleDragFinished(TransferEffects effect)
	{
		_isPressed = false;

		if (_session is not { } session)
			return;

		_session = null;

		// A tree of this process that took the drop completes the session itself, once its work is done; otherwise the drop went to another application.
		if (!session.IsHandled)
			session.Complete(effect == TransferEffects.None ? TransferResult.Canceled() : TransferResult.Reported(effect));

		Hub.Release(session);
		EndWhenCompleted(session);
	}

	/// <inheritdoc/>
	public TransferEffects HandleDragOver(
		TreeListDragPayload payload,
		TreeListHit hit,
		InputModifiers modifiers,
		TransferEffects allowedEffects,
		double pointerY,
		double viewportHeight
	)
	{
		ArgumentNullException.ThrowIfNull(payload);

		// An answer that completes inside the evaluation has nothing to publish yet; the state built below already carries it.
		_latest = null;

		DropContext evaluation = Evaluate(payload, hit, modifiers, osAllowed: allowedEffects);
		double step = AutoScrollOperations.GetStep(pointerY, viewportHeight);

		_latest = (evaluation, step);

		UpdateHover(evaluation);
		Publish(BuildState(evaluation, step));

		return evaluation.Decision.Effect;
	}

	/// <inheritdoc/>
	public void HandleDragLeave()
	{
		CancelPending();
		ClearHover();
		Publish(TreeListDragState.Idle);
	}

	/// <inheritdoc/>
	public TreeListDropResult HandleDrop(TreeListDragPayload payload, TreeListHit hit, InputModifiers modifiers, TransferEffects allowedEffects)
	{
		ArgumentNullException.ThrowIfNull(payload);

		DropContext evaluation = Evaluate(payload, hit, modifiers, osAllowed: allowedEffects);

		CancelPending();
		ClearHover();
		Publish(TreeListDragState.Idle);

		if (!evaluation.Decision.IsAccepted || _drop is null)
			return new TreeListDropResult(TransferEffects.None, Task.FromResult(TransferResult.Canceled()));

		if (payload.Session is { } session)
			session.IsHandled = true;

		return new TreeListDropResult(evaluation.Decision.Effect, RunDropAsync(_drop, evaluation, payload.Session));
	}

	/// <inheritdoc/>
	public void Tick()
	{
		if (!_hasHover || _hoverKey is not { } key)
			return;

		if (_timeProvider.GetElapsedTime(_hoverSince) < _options.AutoExpandDelay)
			return;

		ClearHover();
		_ = _controller.ExpandAsync(key);
	}

	/// <summary>Cancels the drops in flight.</summary>
	public void Dispose()
	{
		CancelPending();

		_lifetime.Cancel();
		_lifetime.Dispose();
	}

	private DropContext Evaluate(TreeListDragPayload payload, TreeListHit hit, InputModifiers modifiers, TransferEffects osAllowed)
	{
		TreeListRowSnapshot<TItem, TKey>? hovered = hit.HasRow ? _controller.GetRowSnapshot(hit.RowIndex) : null;

		// Only a reorderable tree puts a drop beside an ancestor, and only a pointer left of the row can ask for it.
		bool choosesLevel = hovered is not null && _options.ZonePolicy == DropZonePolicy.Reorderable && hit.PointerLevel >= 0 && hit.PointerLevel < hovered.Depth;

		DropRowDescriptor? row = hovered is null
			? null
			: new DropRowDescriptor(Key: hovered.Key, Depth: hovered.Depth, IsContainer: hovered.IsContainer, IsExpanded: hovered.IsExpanded)
			{
				HasParent = hovered.HasParent,
				ParentKey = hovered.ParentKey,
				ClosedAncestors = choosesLevel ? _controller.GetClosedAncestors(hit.RowIndex) : [],
			};

		DropPosition position = DropZoneCalculator.Resolve(hit, row, _options.ZonePolicy);
		TransferEffects allowed = payload.Session is { } session ? osAllowed & session.AllowedEffects : osAllowed;
		bool sameTree = payload.Session?.SourceId == _sourceId;

		TreeListRowSnapshot<TItem, TKey>? target = position.TargetKey is TKey targetKey
			? _controller.GetRowSnapshot(_controller.FindRowIndex(targetKey))
			: null;

		DropOffer<TItem, TKey> offer = new(payload, position, modifiers, AllowedEffects: allowed)
		{
			HasTarget = target is not null,
			TargetItem = target is null ? default : target.Item,
			TargetKey = target is null ? default : target.Key,
			IsSameTree = sameTree,
		};

		return new DropContext(offer, Decide(offer, target, payload.Session));
	}

	private DropDecision Decide(DropOffer<TItem, TKey> offer, TreeListRowSnapshot<TItem, TKey>? target, TreeListDragSession? session)
	{
		if (_drop is null)
			return DropDecision.Reject("This list accepts no drops.");

		if (offer.IsSameTree && target is not null && session is not null)
		{
			IReadOnlyList<TKey> dragged = [.. session.Keys.OfType<TKey>()];

			if (_controller.IsSelfOrDescendant(target.Key, dragged))
				return DropDecision.Reject("An item cannot be dropped into itself.");
		}

		// A policy that answered slowly is asked once for a position, so the pointer resting on it does not start the work again.
		DecisionKey key = new(offer.Position, offer.Modifiers, session);

		if (_pending is { } pending)
		{
			if (pending.Key.Equals(key))
				return pending.Current;

			CancelPending();
		}

		DropDecision decision;

		try
		{
			decision = _drop.Decide(offer);
		}
		catch (Exception exception)
		{
			ReportFault(exception);
			return DropDecision.Reject(exception.Message);
		}

		if (decision.Resolver is { } resolver)
			return StartPending(key, decision, resolver, allowedEffects: offer.AllowedEffects);

		if (decision.IsAccepted && (decision.Effect & offer.AllowedEffects) != decision.Effect)
			return DropDecision.Reject("The source does not allow that effect.");

		return decision;
	}

	private DropDecision StartPending(DecisionKey key, DropDecision decision, Func<CancellationToken, Task<DropDecision>> resolver, TransferEffects allowedEffects)
	{
		CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
		Task<DropDecision> work;

		try
		{
			work = resolver(cancellation.Token);
		}
		catch (Exception exception)
		{
			cancellation.Dispose();
			ReportFault(exception);

			return DropDecision.Reject(exception.Message);
		}

		PendingDecision pending = new(key, cancellation) { Current = decision };

		_pending = pending;
		_ = ResolvePendingAsync(pending, work, allowedEffects);

		// Work that finished at once has already replaced the pending decision.
		return pending.Current;
	}

	// The answer shows only while the pointer is still at the position it was asked for: a pointer that moved on or left cancels the work,
	// and an answer that arrives anyway changes nothing.
	private async Task ResolvePendingAsync(PendingDecision pending, Task<DropDecision> work, TransferEffects allowedEffects)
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
			ReportFault(exception);
			answer = DropDecision.Reject(exception.Message);
		}
		finally
		{
			pending.Cancellation.Dispose();
		}

		if (_pending != pending)
			return;

		if (answer.IsPending)
			answer = DropDecision.Reject("A deferred decision cannot defer again.");
		else if (answer.IsAccepted && (answer.Effect & allowedEffects) != answer.Effect)
			answer = DropDecision.Reject("The source does not allow that effect.");

		pending.Current = answer;

		if (_latest is { } latest)
			Publish(BuildState(latest.Context with { Decision = answer }, latest.AutoScrollStep));
	}

	private void CancelPending()
	{
		if (_pending is not { } pending)
			return;

		_pending = null;
		_latest = null;

		try
		{
			pending.Cancellation.Cancel();
		}
		catch (ObjectDisposedException)
		{
			// The work finished and released its token first, so there is nothing left to cancel.
		}
	}

	private TreeListDragState BuildState(DropContext evaluation, double autoScrollStep)
	{
		DropDecision decision = evaluation.Decision;
		DropPosition position = evaluation.Offer.Position;

		TreeListDragState feedback = new()
		{
			IsOver = true,
			IsAccepted = decision.IsAccepted,
			Effect = decision.Effect,
			Text = decision.IsAccepted || decision.IsPending ? decision.Hint : decision.Reason,
			AutoScrollStep = autoScrollStep,
		};

		if (!decision.IsAccepted)
			return feedback;

		if (position.IsRoot)
			return feedback with { Indicator = DropIndicatorKind.Root };

		int index = position.TargetKey is TKey key ? _controller.FindRowIndex(key) : -1;

		if (index < 0)
			return feedback;

		switch (position.Placement)
		{
			case DropPlacementKind.Before:
				return feedback with { Indicator = DropIndicatorKind.Line, IndicatorRowIndex = index, IndicatorLevel = position.Level };

			case DropPlacementKind.After:
				// The line sits below the last row of the target's subtree, which is the row of the target itself unless it is expanded.
				return feedback with
				{
					Indicator = DropIndicatorKind.Line,
					IndicatorRowIndex = index + _controller.GetSubtreeRowCount(index) - 1,
					IsIndicatorBelow = true,
					IndicatorLevel = position.Level,
				};

			case DropPlacementKind.FirstChild:
				return feedback with
				{
					Indicator = DropIndicatorKind.Line,
					IndicatorRowIndex = index,
					IsIndicatorBelow = true,
					IndicatorLevel = position.Level,
				};

			default:
				int rows = _controller.GetSubtreeRowCount(index);

				return feedback with
				{
					Indicator = rows > 1 ? DropIndicatorKind.Subtree : DropIndicatorKind.Row,
					IndicatorRowIndex = index,
					IndicatorRowCount = rows,
					IndicatorLevel = position.Level,
				};
		}
	}

	private void UpdateHover(DropContext evaluation)
	{
		DropPosition position = evaluation.Offer.Position;

		if (
			evaluation.Decision is { IsAccepted: true, ExpandsTarget: true }
			&& position.Placement == DropPlacementKind.Inside
			&& position.TargetKey is TKey key
			&& _controller.GetRowSnapshot(_controller.FindRowIndex(key)) is { IsExpandable: true, IsExpanded: false }
		)
		{
			if (!_hasHover || _hoverKey is not { } current || !_controller.KeyComparer.Equals(current, key))
			{
				_hasHover = true;
				_hoverKey = key;
				_hoverSince = _timeProvider.GetTimestamp();
			}

			return;
		}

		ClearHover();
	}

	private void ClearHover()
	{
		_hasHover = false;
		_hoverKey = default;
	}

	private void Publish(TreeListDragState feedback)
	{
		if (feedback == State)
			return;

		State = feedback;
		StateChanged?.Invoke(this, EventArgs.Empty);
	}

	private async Task<TransferResult> RunDropAsync(ITreeListDropPolicy<TItem, TKey> drop, DropContext evaluation, TreeListDragSession? session)
	{
		// The system calls the drop handler inside its own message loop, so the work that may raise a dialog resumes after the call returned.
		await Task.Yield();

		TransferResult result;

		try
		{
			result = await drop.DropAsync(evaluation.Offer, evaluation.Decision, _lifetime.Token).ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
			result = TransferResult.Canceled();
		}
		catch (Exception exception)
		{
			ReportFault(exception);
			result = TransferResult.Failed(exception.Message);
		}

		// A drop that brought nothing in leaves the selection of the target alone.
		if (result.NewKeys.Count > 0)
			_controller.SelectTransferred(result.NewKeys);

		session?.Complete(result);

		return result;
	}

	// The hub drops the session once the work behind the drop is done, which can be long after the drag of the system ended.
	private void EndWhenCompleted(TreeListDragSession session)
	{
		if (session.Completion.IsCompleted)
			Hub.End(session);
		else
			_ = session.Completion.ContinueWith(continuationAction: _ => Hub.End(session), cancellationToken: CancellationToken.None, continuationOptions: TaskContinuationOptions.ExecuteSynchronously, scheduler: TaskScheduler.Default);
	}

	private void HandleSessionCompleted(TreeListDragSession session, TransferResult result)
	{
		try
		{
			_source?.HandleDragCompleted(session, result);
		}
		catch (Exception exception)
		{
			ReportFault(exception);
		}
	}

	private void ReportFault(Exception exception)
	{
		try
		{
			_reportFault?.Invoke(exception);
		}
		catch (Exception)
		{
			// The contract of the callback is that it does not throw, and a fault in the fault report has nowhere to go.
		}
	}

	private sealed record DropContext(DropOffer<TItem, TKey> Offer, DropDecision Decision);

	private readonly record struct DecisionKey(DropPosition Position, InputModifiers Modifiers, TreeListDragSession? Session);

	private sealed class PendingDecision(DecisionKey key, CancellationTokenSource cancellation)
	{
		internal DecisionKey Key { get; } = key;

		internal CancellationTokenSource Cancellation { get; } = cancellation;

		/// <summary>The decision that stands for the position: the pending one until the answer arrives, then the answer.</summary>
		internal required DropDecision Current { get; set; }
	}
}
