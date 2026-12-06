namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// Sequences the drag-and-drop of one tree: a drag out of its selected rows and a drag in over its rows.
/// </summary>
/// <typeparam name="TItem">The type of the items of the tree.</typeparam>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
/// <remarks>
/// <para>
/// The coordinator keeps the controller, the press and the zones of the tree, and hands the meaning
/// of a drag to a <see cref="DragSourceCoordinator"/> and a <see cref="DropTargetCoordinator"/>. The drag in progress
/// lives in the <see cref="DragHub"/> it was given, so trees that share a hub exchange items and the others stay apart.
/// The tree refuses a drop on a dragged item or below one before it asks the policy, and refuses an effect
/// that the source or the system does not allow.
/// </para>
/// <para>
/// The work of an accepted drop runs after the drop callback of the system returns, so a dialog of the policy stays
/// out of the callback. The members belong to the UI thread.
/// </para>
/// <para>
/// The host owns the coordinator, and a view of the tree does not dispose it. After <see cref="Dispose"/>,
/// <see cref="HandleDragOver"/> and <see cref="HandleDrop"/> throw <see cref="ObjectDisposedException"/>, so
/// dispose it after the view stopped using it.
/// </para>
/// </remarks>
public sealed class TreeListDragCoordinator<TItem, TKey> : ITreeListDragCoordinator, IDropTargetLayout, IDisposable
	where TKey : notnull
{
	private readonly TreeListController<TItem, TKey> _controller;
	private readonly DragSourceCoordinator _source;
	private readonly DropTargetCoordinator _target;
	private readonly TreeListDragCoordinatorOptions _options;

	private bool _isPressed;

	/// <summary>Creates a coordinator for a tree.</summary>
	/// <param name="controller">The controller of the tree.</param>
	/// <param name="hub">The hub that holds the drag in progress; trees that exchange items share one.</param>
	/// <param name="sourcePolicy">
	/// What the tree lets the user drag out, or <see langword="null"/> for a tree that cannot be dragged from.
	/// </param>
	/// <param name="dropPolicy">
	/// What the tree accepts, or <see langword="null"/> for a tree that accepts no drop.
	/// </param>
	/// <param name="options">The coordinator options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="timeProvider">
	/// The clock of the auto-expand delay, or <see langword="null"/> for the system clock.
	/// </param>
	/// <param name="reportFault">
	/// Receives each failure the coordinator contained, such as a policy that threw. It runs on the thread
	/// of the failure and must not throw. A <see langword="null"/> value drops the failures.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="controller"/> or <paramref name="hub"/> is <see langword="null"/>.
	/// </exception>
	public TreeListDragCoordinator(
		TreeListController<TItem, TKey> controller,
		DragHub hub,
		IDragSourcePolicy? sourcePolicy = null,
		IDropPolicy? dropPolicy = null,
		TreeListDragCoordinatorOptions? options = null,
		TimeProvider? timeProvider = null,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(controller);
		ArgumentNullException.ThrowIfNull(hub);

		_controller = controller;
		_options = options ?? TreeListDragCoordinatorOptions.Default;

		_source = new DragSourceCoordinator(hub, sourcePolicy, _options.Drag, reportFault);
		_target = new DropTargetCoordinator(layout: this, policy: dropPolicy, HandleTransferred, options: _options.Drag, timeProvider, reportFault);
		_target.StateChanged += (_, _) => StateChanged?.Invoke(this, EventArgs.Empty);
	}

	/// <inheritdoc/>
	public event EventHandler? StateChanged;

	/// <inheritdoc/>
	public DragHub Hub => _source.Hub;

	/// <inheritdoc/>
	public DropState State => _target.State;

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
	public SystemDragRequest? StartDrag()
	{
		if (!_isPressed)
			return null;

		IReadOnlyList<TreeListRowSnapshot<TItem, TKey>> roots = _controller.GetSelectedRoots();

		if (roots.Count == 0)
			return null;

		SystemDragRequest? request = _source.StartDrag(
			source: _controller,
			items: [.. roots.Select(root => (object?)root.Item).OfType<object>()],
			itemType: typeof(TItem),
			firstItemLabel: roots[0].Descriptor.Label,
			keys: [.. roots.Select(root => (object)root.Key)]
		);

		if (request is null)
			return null;

		_isPressed = false;

		_controller.CancelPress();
		return request;
	}

	/// <inheritdoc/>
	public void HandleDragFinished(TransferEffects effect)
	{
		_isPressed = false;
		_source.HandleDragFinished(effect);
	}

	/// <inheritdoc/>
	public TransferEffects HandleDragOver(
		DragPayload payload,
		DropHit hit,
		InputModifiers modifiers,
		TransferEffects allowedEffects,
		double pointerY,
		double viewportHeight
	)
	{
		ArgumentNullException.ThrowIfNull(payload);

		DropTargetRequest request = CreateRequest(
			payload,
			hit,
			modifiers,
			allowedEffects,
			pointerY,
			autoScrollStep: AutoScrollCalculator.GetStep(pointerY, viewportHeight)
		);

		return _target.HandleDragOver(request);
	}

	/// <inheritdoc/>
	public void HandleDragLeave() => _target.HandleDragLeave();

	/// <inheritdoc/>
	public DropResult HandleDrop(DragPayload payload, DropHit hit, InputModifiers modifiers, TransferEffects allowedEffects, double pointerY = 0.0)
	{
		ArgumentNullException.ThrowIfNull(payload);

		DropTargetRequest request = CreateRequest(payload, hit, modifiers, allowedEffects, pointerY, autoScrollStep: 0.0);
		return _target.HandleDrop(request);
	}

	/// <inheritdoc/>
	public void Tick() => _target.Tick();

	/// <summary>
	/// Cancels the drops in flight. A later <see cref="HandleDragOver"/> or <see cref="HandleDrop"/> throws
	/// <see cref="ObjectDisposedException"/>.
	/// </summary>
	public void Dispose() => _target.Dispose();

	/// <inheritdoc/>
	int IDropTargetLayout.IndexOf(object key) => key is TKey typed ? _controller.FindRowIndex(typed) : -1;

	/// <inheritdoc/>
	int IDropTargetLayout.GetSubtreeCount(int index) => _controller.GetSubtreeRowCount(index);

	/// <inheritdoc/>
	bool IDropTargetLayout.IsInsideDragged(object key, IReadOnlyList<object> draggedKeys) =>
		key is TKey typed && _controller.IsSelfOrDescendant(typed, [.. draggedKeys.OfType<TKey>()]);

	/// <inheritdoc/>
	DropItemDescriptor? IDropTargetLayout.GetDescriptor(int index) =>
		_controller.GetRowSnapshot(index) is { } row ? Describe(row, index, includeEndingAncestors: false) : null;

	/// <inheritdoc/>
	Task IDropTargetLayout.ExpandAsync(object key, CancellationToken cancellationToken) =>
		key is TKey typed ? _controller.ExpandAsync(typed, cancellationToken) : Task.CompletedTask;

	private DropTargetRequest CreateRequest(
		DragPayload payload,
		DropHit hit,
		InputModifiers modifiers,
		TransferEffects allowedEffects,
		double pointerY,
		double autoScrollStep
	)
	{
		TreeListRowSnapshot<TItem, TKey>? hovered = hit.HasItem ? _controller.GetRowSnapshot(hit.ItemIndex) : null;

		// Only a reorderable tree puts a drop beside an ancestor, and only a pointer left of the row can ask for it.
		bool choosesLevel =
			hovered is not null && _options.ZonePolicy == DropZonePolicy.Reorderable && hit.PointerLevel >= 0 && hit.PointerLevel < hovered.Depth;

		DropItemDescriptor? row = hovered is null ? null : Describe(hovered, hit.ItemIndex, includeEndingAncestors: choosesLevel);
		DropPosition position = DropZoneResolver.Resolve(hit, row, _options.ZonePolicy);

		TreeListRowSnapshot<TItem, TKey>? target = position.TargetKey is TKey targetKey
			? _controller.GetRowSnapshot(_controller.FindRowIndex(targetKey))
			: null;

		return new DropTargetRequest(payload, position, modifiers, allowedEffects)
		{
			PointerX = hit.Offset,
			PointerY = pointerY,
			AutoScrollStep = autoScrollStep,
			TargetItem = target is null ? null : target.Item,
			IsFromTarget = payload.Session?.SourceId == _source.SourceId,
		};
	}

	private DropItemDescriptor Describe(TreeListRowSnapshot<TItem, TKey> row, int index, bool includeEndingAncestors)
	{
		return new(Key: row.Key, Depth: row.Depth, IsContainer: row.IsContainer, IsExpanded: row.IsExpanded)
		{
			IsExpandable = row.IsExpandable,
			HasParent = row.HasParent,
			ParentKey = row.ParentKey,
			EndingAncestors = includeEndingAncestors ? _controller.GetEndingAncestors(index) : [],
		};
	}

	private void HandleTransferred(TransferResult result) => _controller.SelectTransferred(result.NewKeys);
}
