using System.Collections;
#if AVALONIA
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif // AVALONIA

/// <summary>
/// Wires one element to the drag and drop of the core: it starts a drag from a press and takes the drags and drops
/// that reach it.
/// </summary>
/// <remarks>
/// <para>
/// The attacher is the built-in handler of <see cref="DragAndDropBehavior"/>.
/// It reads the pointer, finds the item under it, hands the meaning to a <see cref="DragSourceCoordinator"/>
/// and a <see cref="DropTargetCoordinator"/>, and draws the indicator from the state of the second. A policy decides
/// what is dragged and what is accepted, and the attacher never changes a list itself.
/// </para>
/// <para>
/// The members belong to the UI thread. The pointer, drag and drop handlers are internal so a test
/// can feed them inputs, because the system drag of WPF is a modal loop that a test cannot enter.
/// </para>
/// </remarks>
internal sealed class DragAndDropAttacher : IDisposable
{
	private static readonly TimeSpan s_frameInterval = TimeSpan.FromMilliseconds(50.0);

	private readonly Element _element;
	private readonly IItemsLayout _layout;
	private readonly DropIndicatorPresenter _indicator;
	private readonly DragPreviewPresenter _preview = new();
	private readonly DragHub _ownHub = new();
	private readonly IDragSourcePolicy _defaultSource = new ListDragSourcePolicy();
	private readonly IDropPolicy _defaultDrop = new ListDropPolicy();
	private readonly Func<Element, object?, SystemDragRequest, Task<TransferEffects>> _startDragAsync;

	private IDisposable? _sourceSubscription;
	private IDisposable? _targetSubscription;
	private IDisposable? _tick;

	private DragSourceCoordinator? _source;
	private DragHub? _sourceHub;
	private IDragSourcePolicy? _sourcePolicy;
	private DragOptions? _sourceOptions;

	private DropTargetCoordinator? _target;
	private IDropPolicy? _targetPolicy;
	private DragOptions? _targetOptions;

	private PendingInput? _press;
	private bool _isDragging;
	private int _epoch;
	private DropInput? _lastInput;
	private double _scrollRemainder;

	private bool _hasReportedMismatch;
	private bool _isDisposed;

	internal DragAndDropAttacher(Element element)
		: this(element, startDragAsync: SystemDrag.StartAsync) { }

	// A test replaces the start of the drag of the operating system, which only a real pointer can end.
	internal DragAndDropAttacher(Element element, Func<Element, object?, SystemDragRequest, Task<TransferEffects>> startDragAsync)
	{
		_element = element;
		_startDragAsync = startDragAsync;
		_layout = ItemsControlSeam.IsTree(element) ? new TreeItemsLayout(element) : new ItemsLayout(element);
		_indicator = new DropIndicatorPresenter(element, _layout);
	}

	/// <summary>
	/// The adorner that shows the indicator of the drag in progress, or <see langword="null"/> while none is shown.
	/// </summary>
	internal DropAdorner? Adorner => _indicator.Adorner;

	/// <summary>The state of the drag over the element, which the indicator shows.</summary>
	internal DropState State => _target?.State ?? DropState.Idle;

	/// <summary>Brings the subscriptions in line with the roles the element has now.</summary>
	internal void Update()
	{
		bool isSource = DragAndDropBehavior.GetIsDragSource(_element);
		bool isTarget = DragAndDropBehavior.GetIsDropTarget(_element);

		if (isSource || isTarget)
		{
			_sourceSubscription ??= ItemsControlSeam.AttachSource(
				element: _element,
				pressed: HandlePress,
				moved: HandleMove,
				released: HandleRelease,
				reordered: HandleKey
			);
		}
		else
		{
			DisposeSubscription(ref _sourceSubscription);
		}

		if (isTarget)
		{
			_targetSubscription ??= SystemDrag.AttachTarget(target: _element, dragOver: HandleDragOver, dragLeave: HandleDragLeave, drop: HandleDrop);
		}
		else
		{
			DisposeSubscription(ref _targetSubscription);
			EndHover();
		}

		if (!isSource)
			_press = null;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		DisposeSubscription(ref _sourceSubscription);
		DisposeSubscription(ref _targetSubscription);

		EndHover();

		_preview.Dispose();
		_target?.Dispose();
		_target = null;
	}

	/// <summary>
	/// Takes the press of the primary button on the element, which may start a drag once the pointer moves
	/// past the threshold.
	/// </summary>
	/// <param name="input">Where the press happened.</param>
	/// <returns>
	/// <see langword="true"/> when the press must not reach the control, because the control would change the selection
	/// on it.
	/// </returns>
	internal bool HandlePress(SourceInput input)
	{
		if (!DragAndDropBehavior.GetIsDragSource(_element) || _isDragging)
			return false;

		_press = null;

		_layout.Invalidate();

		if (
			!input.IsPrimaryDown
			|| ItemsControlSeam.IsInteractive(input.Source, _element)
			|| ItemsControlSeam.HasNearerSource(input.Source, _element)
		)
		{
			return false;
		}

		int index = -1;
		bool isDeferred = false;

		if (_layout.IsItemsControl)
		{
			if (_layout.FindItemAt(input.X, input.Y) is not { } bounds)
				return false;

			index = bounds.Index;

			// The engines change the selection on the press, so a press on a selected row of a selection would lose the other rows. The release applies
			// it as the control would have, unless a drag started first.
			isDeferred = !input.Modifiers.HasFlag(InputModifiers.Shift) && _layout.IsSelected(index) && _layout.GetSelectedItems().Count > 1;
		}

		_press = new PendingInput(input, index, isDeferred);
		return isDeferred;
	}

	/// <summary>
	/// Takes a move of the pointer, which starts the drag once a pressed pointer passed the threshold.
	/// </summary>
	/// <param name="input">Where the pointer is.</param>
	internal void HandleMove(SourceInput input)
	{
		if (_press is not { } press || _isDragging)
			return;

		if (!input.IsPrimaryDown)
		{
			_press = null;
			return;
		}

		(double thresholdX, double thresholdY) = ItemsControlSeam.GetDragThreshold();

		if (Math.Abs(input.X - press.Input.X) < thresholdX && Math.Abs(input.Y - press.Input.Y) < thresholdY)
			return;

		_press = null;
		StartDrag(press);
	}

	/// <summary>Takes the release of the primary button, which applies a deferred press that started no drag.</summary>
	/// <param name="input">Where the release happened.</param>
	internal void HandleRelease(SourceInput input)
	{
		if (_press is not { } press)
			return;

		_press = null;

		if (!press.IsDeferred)
			return;

		if (press.Input.Modifiers.HasFlag(InputModifiers.Primary))
			_layout.ToggleSelection(press.Index);
		else
			_layout.SelectOnly(press.Index);
	}

	/// <summary>Takes the key that moves the selected items by one place.</summary>
	/// <param name="delta">-1 for the key that moves them toward the start, 1 toward the end.</param>
	/// <returns><see langword="true"/> when the key was taken.</returns>
	internal bool HandleKey(int delta)
	{
		if (
			!DragAndDropBehavior.GetIsDropTarget(_element)
			|| !DragAndDropBehavior.GetReorderWithKeys(_element)
			|| !_layout.IsItemsControl
			|| _layout.HasOrderedView
		)
		{
			return false;
		}

		_layout.Invalidate();

		// The selected items move among their siblings, so they are the ones that the list of the first of them holds.
		if (_layout.GetSelectedItems() is not { Count: > 0 } selected || _layout.GetListOf(selected[0]) is not { } list)
			return false;

		object[] moving = [.. selected.Where(list.Contains)];

		// The key is a drop beside the neighbor, so the policy of the target decides it as it decides a drag, and a host policy that refuses a drop
		// refuses the key too.
		IReadOnlyList<int>? indexes = FindIndexes(list, items: moving, pressed: null, pressedIndex: -1);

		if (DropRequest.CreateMove(list, items: moving, delta, itemIndexes: indexes) is not { } request)
			return true;

		IDropPolicy policy = GetDropPolicy();

		_ = MoveAsync(policy, request);
		return true;
	}

	/// <summary>Takes a drag over the element.</summary>
	/// <param name="input">What the drag carries and where the pointer is.</param>
	/// <returns>The single effect to hand back to the system.</returns>
	internal TransferEffects HandleDragOver(DropInput input)
	{
		// A leave that was posted before this event is a hand-over from one item to the next, not the end of the hover.
		_epoch++;
		_lastInput = input;

		_layout.Invalidate();

		if (!TryBuildRequest(input, out DropTargetRequest request) || EnsureTarget() is not { } target)
			return TransferEffects.None;

		_tick ??= DragAndDropSeam.StartTimer(s_frameInterval, HandleTick);

		return target.HandleDragOver(in request);
	}

	/// <summary>Takes the leave of a drag, which ends the hover unless an enter or an over follows at once.</summary>
	internal void HandleDragLeave()
	{
		// The position of a leave is stale, and the leave of a row arrives together with the enter of the next one. A check after the pending input
		// ends the hover only when nothing came of the same target in between.
		int epoch = _epoch;

		ItemsControlSeam.Post(
			_element,

			() =>
			{
				if (_epoch == epoch)
					EndHover();
			}
		);
	}

	/// <summary>Takes a drop on the element.</summary>
	/// <param name="input">What the drag carries and where the pointer is.</param>
	/// <returns>The single effect to hand back to the system.</returns>
	internal TransferEffects HandleDrop(DropInput input)
	{
		_epoch++;

		StopTick();
		_layout.Invalidate();

		if (!TryBuildRequest(input, out DropTargetRequest request) || EnsureTarget() is not { } target)
		{
			EndHover();
			return TransferEffects.None;
		}

		DropResult result = target.HandleDrop(in request);

		_ = ObserveAsync(result.Completion);

		EndHover();

		return result.Effect;
	}

	private bool TryBuildRequest(DropInput input, out DropTargetRequest request)
	{
		request = default;

		DragHub hub = GetHub();
		DragPayload payload = hub.ReadPayload(input.DescriptorText, input.FilePaths, input.Text);

		if (payload.IsFromOtherHub)
		{
			Refuse(GetOptions().OtherHubText, input);

			if (!_hasReportedMismatch)
			{
				_hasReportedMismatch = true;

				ReportFault(
					new InvalidOperationException(
						"The source of the drag belongs to another DragHub. Set DragAndDropBehavior.Hub on an ancestor of both controls."
					)
				);
			}

			return false;
		}

		ItemPlacement place = _layout.IsItemsControl
			? _layout.Locate(input.X, input.Y)
			: new ItemPlacement(
				Position: new DropPosition(TargetKey: null, DropPlacementKind.Inside, Level: 0),
				Item: null,
				List: null,
				InsertIndex: -1
			);

		// A sorted or grouped view shows the items in an order that the list does not keep, so a drop beside an item would land elsewhere.
		if (_layout.IsItemsControl && _layout.HasOrderedView && payload.Session?.Origin is IList origin && ReferenceEquals(origin, place.List))
		{
			Refuse(GetOptions().OrderedViewText, input);
			return false;
		}

		request = new DropTargetRequest(payload, Position: place.Position, Modifiers: input.Modifiers, AllowedEffects: input.AllowedEffects)
		{
			PointerX = input.X,
			PointerY = input.Y,
			AutoScrollStep = GetAutoScrollStep(input),
			TargetItem = place.Item,
			TargetList = place.List,
			InsertIndex = place.InsertIndex,
			IsFromTarget = payload.Session is { } session && _source is { } source && session.SourceId == source.SourceId,
		};

		return true;
	}

	// The element refuses what no policy was asked about: it ends the hover and says why beside the pointer.
	private void Refuse(string reason, DropInput input)
	{
		_target?.HandleDragLeave();
		_indicator.ShowMessage(reason, input.X, input.Y);
	}

	private double GetAutoScrollStep(DropInput input)
	{
		if (!DragAndDropBehavior.GetAutoScroll(_element) || !_layout.IsItemsControl)
			return 0.0;

		bool isHorizontal = _layout.IsHorizontal;
		(double width, double height) = ItemsControlSeam.GetSize(_element);

		return AutoScrollCalculator.GetStep(isHorizontal ? input.X : input.Y, isHorizontal ? width : height);
	}

	private void HandleTick()
	{
		_layout.Invalidate();
		_target?.Tick();

		double step = _target?.State.AutoScrollStep ?? 0.0;

		if (step == 0.0 || !_layout.IsItemsControl)
			return;

		bool isHorizontal = _layout.IsHorizontal;
		double unit = ItemsControlSeam.GetScrollUnit(_element, isHorizontal);

		_scrollRemainder += step;

		double amount = Math.Truncate(_scrollRemainder / unit);

		if (amount == 0.0)
			return;

		_scrollRemainder -= amount * unit;

		// The items move under a pointer that rests, so the place is measured again.
		if (ItemsControlSeam.ScrollBy(_element, amount, isHorizontal) && _lastInput is { } last)
			_ = HandleDragOver(last);
	}

	private void StopTick()
	{
		_tick?.Dispose();

		_tick = null;
		_scrollRemainder = 0.0;
	}

	private void EndHover()
	{
		StopTick();

		_target?.HandleDragLeave();
		_indicator.Hide();

		_lastInput = null;
		_hasReportedMismatch = false;
	}

	private void StartDrag(PendingInput press)
	{
		_layout.Invalidate();

		IList? origin = null;
		IReadOnlyList<int>? originIndexes = null;
		IReadOnlyList<object> items;

		if (_layout.IsItemsControl)
		{
			items = _layout.GetSelectedItems();

			object? pressed = _layout.GetItem(press.Index);

			if (pressed is not null && !items.Any(item => Equals(item, pressed)))
				items = [pressed];

			// The items leave the list that holds the pressed one, so a tree drags the siblings of the pressed item, and a node that is selected with
			// its child drags alone.
			origin = pressed is null ? _layout.List : _layout.GetListOf(pressed);

			if (origin is not null && ItemsControlSeam.IsTree(_element))
				items = [.. items.Where(origin.Contains)];

			// A flat list numbers its containers like its list, and the row of a tree does not.
			originIndexes = FindIndexes(list: origin, items, pressed, pressedIndex: ItemsControlSeam.IsTree(_element) ? -1 : press.Index);
		}
		else
		{
			items = [ItemsControlSeam.GetDataContext(_element) ?? _element];
		}

		if (items.Count == 0 || EnsureSource() is not { } source)
			return;

		SystemDragRequest? request = source.StartDrag(
			source: _element,
			items,
			itemType: items[0].GetType(),
			firstItemLabel: items[0].ToString() ?? string.Empty,
			keys: null,
			origin,
			originIndexes
		);

		if (request is not null)
			_ = RunDragAsync(source, request, press.Input.Event);
	}

	// The place of each item in a list. Two items of a list can be equal, so the pressed item takes the place that was pressed, every other item takes
	// a place that holds the same instance, and only then a place that holds an equal item and that no other item took.
	private static int[]? FindIndexes(IList? list, IReadOnlyList<object> items, object? pressed, int pressedIndex)
	{
		if (list is null)
			return null;

		int[] indexes = [.. items.Select(_ => -1)];
		HashSet<int> taken = [];

		if (pressed is not null && pressedIndex >= 0 && pressedIndex < list.Count && IsSameItem(list[pressedIndex], pressed))
		{
			int position = -1;

			for (int index = 0; index < items.Count && position < 0; index++)
			{
				if (ReferenceEquals(items[index], pressed))
					position = index;
			}

			if (position < 0)
				position = items.ToList().FindIndex(item => Equals(item, pressed));

			if (position >= 0)
			{
				indexes[position] = pressedIndex;
				_ = taken.Add(pressedIndex);
			}
		}

		for (int position = 0; position < items.Count; position++)
		{
			if (indexes[position] >= 0)
				continue;

			int found = FindUntaken(list, item: items[position], taken, byReference: true);

			if (found < 0)
				found = FindUntaken(list, item: items[position], taken, byReference: false);

			if (found < 0)
				return null;

			indexes[position] = found;
			_ = taken.Add(found);
		}

		return indexes;
	}

	// An item of a reference type is at the place that holds that instance, because an equal item is another item.
	private static bool IsSameItem(object? held, object item) => item.GetType().IsValueType ? Equals(held, item) : ReferenceEquals(held, item);

	private static int FindUntaken(IList list, object item, HashSet<int> taken, bool byReference)
	{
		for (int index = 0; index < list.Count; index++)
		{
			if (!taken.Contains(index) && (byReference ? IsSameItem(list[index], item) : Equals(list[index], item)))
				return index;
		}

		return -1;
	}

	private async Task RunDragAsync(DragSourceCoordinator source, SystemDragRequest request, object? pressEvent)
	{
		TransferEffects effect = TransferEffects.None;

		_isDragging = true;

		try
		{
			ShowPreview(request);
			effect = await _startDragAsync(_element, pressEvent, request).ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			ReportFault(exception);
		}
		finally
		{
			_isDragging = false;
			_preview.Close();
			source.HandleDragFinished(effect);
			EndHover();
		}
	}

	// A preview that cannot be shown costs the drag its picture and nothing else.
	private void ShowPreview(SystemDragRequest request)
	{
		if (!DragAndDropBehavior.GetShowsPreview(_element))
			return;

		try
		{
			_preview.Show(
				owner: _element,
				new DragPreviewModel(request.Session.Items, request.Label),
				DragAndDropBehavior.GetPreviewTemplate(_element)
			);
		}
		catch (Exception exception)
		{
			ReportFault(exception);
		}
	}

	private async Task MoveAsync(IDropPolicy policy, DropRequest request)
	{
		try
		{
			DropDecision decision = policy.Decide(request);

			if (!decision.IsAccepted)
				return;

			TransferResult result = await policy.DropAsync(request, decision, CancellationToken.None).ConfigureAwait(true);

			if (result.NewKeys.Count > 0)
				HandleTransferred(result);
		}
		catch (Exception exception)
		{
			ReportFault(exception);
		}
	}

	private async Task ObserveAsync(Task<TransferResult> completion)
	{
		try
		{
			_ = await completion.ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			ReportFault(exception);
		}
	}

	// A drop that brought items in selects them and focuses the control, so a move inside one list leaves the moved items selected although the list
	// removed and inserted them.
	private void HandleTransferred(TransferResult result)
	{
		if (!_layout.IsItemsControl)
			return;

		object[] items = [.. result.NewKeys.Where(key => _layout.GetListOf(key) is not null)];

		if (items.Length > 0)
			_layout.SelectItems(items);

		ItemsControlSeam.Focus(_element);
	}

	private void HandleStateChanged(object? sender, EventArgs e)
	{
		if (sender is DropTargetCoordinator target)
			_indicator.Update(target.State, _lastInput?.X ?? 0.0, _lastInput?.Y ?? 0.0);
	}

	private DragHub GetHub() => DragAndDropBehavior.GetHub(_element) ?? _ownHub;

	private DragOptions GetOptions() => DragAndDropBehavior.GetOptions(_element) ?? DragOptions.Default;

	private IDropPolicy GetDropPolicy() => DragAndDropBehavior.GetDropPolicy(_element) ?? _defaultDrop;

	// A coordinator holds its hub or its policy, so a change of either builds a new one for the next drag.
	private DragSourceCoordinator? EnsureSource()
	{
		IDragSourcePolicy? policy = DragAndDropBehavior.GetSourcePolicy(_element) ?? (_layout.IsItemsControl ? _defaultSource : null);
		DragHub hub = GetHub();
		DragOptions options = GetOptions();

		if (
			_source is null
			|| !ReferenceEquals(_sourceHub, hub)
			|| !ReferenceEquals(_sourcePolicy, policy)
			|| !ReferenceEquals(_sourceOptions, options)
		)
		{
			_source = new DragSourceCoordinator(hub, policy, options, ReportFault);
			_sourceHub = hub;
			_sourcePolicy = policy;
			_sourceOptions = options;
		}

		return _source;
	}

	private DropTargetCoordinator? EnsureTarget()
	{
		if (!DragAndDropBehavior.GetIsDropTarget(_element))
			return null;

		IDropPolicy? policy =
			DragAndDropBehavior.GetDropPolicy(_element) ?? (_layout.IsItemsControl && _layout.List is not null ? _defaultDrop : null);

		DragOptions options = GetOptions();

		if (_target is null || !ReferenceEquals(_targetPolicy, policy) || !ReferenceEquals(_targetOptions, options))
		{
			if (_target is not null)
			{
				_target.StateChanged -= HandleStateChanged;
				_target.Dispose();
			}

			_target = new DropTargetCoordinator(layout: _layout, policy, HandleTransferred, options, reportFault: ReportFault);
			_target.StateChanged += HandleStateChanged;

			_targetPolicy = policy;
			_targetOptions = options;
		}

		return _target;
	}

	private void ReportFault(Exception exception)
	{
		try
		{
			DragAndDropBehavior.GetReportFault(_element)?.Invoke(exception);
		}
		catch (Exception) when (!_isDisposed)
		{
			// The host's callback must not throw; a fault that it raised itself has nowhere else to go.
		}
	}

	private static void DisposeSubscription(ref IDisposable? subscription)
	{
		subscription?.Dispose();
		subscription = null;
	}

	/// <summary>A press that may become a drag.</summary>
	/// <param name="Input">Where the press happened.</param>
	/// <param name="Index">
	/// The index of the item under the pointer, or -1 for an element that is no items control.
	/// </param>
	/// <param name="IsDeferred">Whether the control did not see the press, so the release applies it.</param>
	private sealed record PendingInput(SourceInput Input, int Index, bool IsDeferred);
}
