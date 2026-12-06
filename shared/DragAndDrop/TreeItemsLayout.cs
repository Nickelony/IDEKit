using System.Collections;
#if AVALONIA
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif // AVALONIA

/// <summary>
/// The layout of the rows of a tree view, which turns a pointer position into the place
/// a drop lands before, after or inside a node.
/// </summary>
/// <param name="element">The tree view whose rows the layout measures.</param>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The rows are the shown nodes in the order the tree draws them, and the key of a position is the index
/// of a row, boxed.
/// </description>
/// </item>
/// <item>
/// <description>
/// A node holds its children in the <c>ItemsSource</c> that a hierarchical template gives its container.
/// A drop beside a node lands in the list of its parent, a drop inside lands in the list of the node, and a node
/// whose container has no such list takes no drop inside.
/// </description>
/// </item>
/// <item>
/// <description>
/// The zones are those of the tree list in <see cref="DropZoneResolver"/>: a leaf splits at half its height,
/// and a node that holds items takes the middle half inside.
/// </description>
/// </item>
/// <item>
/// <description>
/// A pointer left of the item under it lands beside the nearest ancestor whose last row that item is.
/// </description>
/// </item>
/// <item>
/// <description>
/// The rows are measured once for each pointer event, because measuring a row reads its template,
/// and <see cref="Invalidate"/> starts the next event.
/// </description>
/// </item>
/// <item><description>The members belong to the UI thread.</description></item>
/// </list>
/// </remarks>
internal sealed class TreeItemsLayout(Element element) : IItemsLayout
{
	private const double FallbackIndent = 19.0;

	private readonly List<TreeRow> _rows = [];

	private bool _isLoaded;

	/// <inheritdoc/>
	public bool IsItemsControl => true;

	/// <inheritdoc/>
	public IList? List => ItemsControlSeam.GetList(element);

	/// <inheritdoc/>
	public bool HasOrderedView => false;

	/// <inheritdoc/>
	public bool IsHorizontal => false;

	/// <inheritdoc/>
	public int IndexOf(object key) => key is int index && index >= 0 && index < _rows.Count ? index : -1;

	/// <inheritdoc/>
	public int GetSubtreeCount(int index)
	{
		if (index < 0 || index >= _rows.Count)
			return 0;

		int depth = _rows[index].Depth;
		int count = 1;

		while (index + count < _rows.Count && _rows[index + count].Depth > depth)
			count++;

		return count;
	}

	/// <inheritdoc/>
	public bool IsInsideDragged(object key, IReadOnlyList<object> draggedKeys)
	{
		int index = IndexOf(key);

		if (index < 0)
			return false;

		for (int row = index; row >= 0; row = _rows[row].ParentRow)
		{
			if (_rows[row].Item is { } item && draggedKeys.Any(dragged => Equals(dragged, item)))
				return true;
		}

		return false;
	}

	/// <inheritdoc/>
	public DropItemDescriptor? GetDescriptor(int index) => GetDescriptor(index, includeEndingAncestors: false);

	// The zone of a drop at the left of a row closes folders, so its own resolution asks for the folders whose subtree the row ends.
	private DropItemDescriptor? GetDescriptor(int index, bool includeEndingAncestors)
	{
		if (index < 0 || index >= _rows.Count)
			return null;

		TreeRow row = _rows[index];

		DropItemDescriptor descriptor = new(Key: index, Depth: row.Depth, IsContainer: row.ChildList is not null, IsExpanded: row.IsExpanded)
		{
			IsExpandable = row.ChildList is { Count: > 0 },
			HasParent = row.ParentRow >= 0,
			ParentKey = row.ParentRow >= 0 ? row.ParentRow : null,
		};

		return includeEndingAncestors ? descriptor with { EndingAncestors = GetEndingAncestors(index) } : descriptor;
	}

	/// <inheritdoc/>
	public Task ExpandAsync(object key, CancellationToken cancellationToken)
	{
		if (IndexOf(key) is >= 0 and var index)
			ItemsControlSeam.ExpandRow(element, _rows[index].Container);

		Invalidate();

		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public void Invalidate() => _isLoaded = false;

	/// <inheritdoc/>
	public ItemBounds? FindItemAt(double x, double y)
	{
		EnsureRows();

		foreach (TreeRow row in _rows)
		{
			if (y >= row.Bounds.Top && y < row.Bounds.Top + row.Bounds.Height)
				return row.Bounds;
		}

		return null;
	}

	/// <inheritdoc/>
	public ItemPlacement Locate(double x, double y)
	{
		EnsureRows();

		IList? root = List;

		if (_rows.Count == 0)
		{
			return new ItemPlacement(
				Position: new DropPosition(TargetKey: null, DropPlacementKind.Inside, Level: 0),
				Item: null,
				List: root,
				InsertIndex: root?.Count ?? -1
			);
		}

		(int index, double fraction) = FindRow(y);

		(double step, double rootLeft) = GetIndent();
		int level = step > 0.0 ? Math.Max(0, (int)Math.Floor((x - rootLeft) / step)) : -1;

		DropHit hit = new(ItemIndex: index, fraction, Offset: x, SegmentIndex: -1, PointerLevel: level);
		DropPosition position = DropZoneResolver.Resolve(hit, GetDescriptor(index, includeEndingAncestors: true), DropZonePolicy.Reorderable);

		TreeRow target = position.TargetKey is int targetIndex && targetIndex >= 0 && targetIndex < _rows.Count ? _rows[targetIndex] : _rows[index];
		IList? list = position.Placement is DropPlacementKind.Inside or DropPlacementKind.FirstChild ? target.ChildList : target.SiblingList;
		int insertIndex = GetInsertIndex(list, target, position.Placement);

		return new ItemPlacement(position, Item: target.Item, list, insertIndex);
	}

	/// <inheritdoc/>
	public ItemBounds? GetBounds(int index)
	{
		EnsureRows();

		if (index < 0 || index >= _rows.Count)
			return null;

		ItemBounds bounds = _rows[index].Bounds;
		(double width, _) = ItemsControlSeam.GetSize(element);

		return bounds with
		{
			Width = Math.Max(0.0, width - bounds.Left),
		};
	}

	/// <inheritdoc/>
	public ItemBounds? GetHighlightBounds(int index, int count)
	{
		EnsureRows();

		if (index < 0 || index >= _rows.Count)
			return null;

		ItemBounds first = _rows[index].Bounds;
		ItemBounds last = _rows[Math.Min(index + Math.Max(count, 1) - 1, _rows.Count - 1)].Bounds;

		(double width, _) = ItemsControlSeam.GetSize(element);

		return new ItemBounds(index, Left: 0.0, Top: first.Top, width, Height: last.Top + last.Height - first.Top);
	}

	/// <inheritdoc/>
	public double GetLevelOffset(int index, int level)
	{
		if (index < 0 || index >= _rows.Count)
			return 0.0;

		(double step, _) = GetIndent();

		return (level - _rows[index].Depth) * step;
	}

	/// <inheritdoc/>
	public object? GetItem(int index) => index >= 0 && index < _rows.Count ? _rows[index].Item : null;

	/// <inheritdoc/>
	public IList? GetListOf(object item)
	{
		// The containers of items that a move put in place exist only after the next layout.
		element.UpdateLayout();
		Invalidate();

		EnsureRows();

		foreach (TreeRow row in _rows)
		{
			if (Equals(row.Item, item))
				return row.SiblingList;
		}

		return null;
	}

	/// <inheritdoc/>
	public IReadOnlyList<object> GetSelectedItems()
	{
		EnsureRows();

		IReadOnlyList<object> selected = ItemsControlSeam.GetSelectedTreeItems(element);

		if (selected.Count == 0)
			return [];

		// The control lists the selection in the order it was made, and a drag carries it in the order the tree shows.
		return [.. _rows.Select(row => row.Item).OfType<object>().Where(item => selected.Any(chosen => Equals(chosen, item)))];
	}

	/// <inheritdoc/>
	public bool IsSelected(int index) =>
		index >= 0 && index < _rows.Count && ItemsControlSeam.IsRowSelected(element, _rows[index].Container, _rows[index].Item);

	/// <inheritdoc/>
	public void SelectOnly(int index)
	{
		if (index >= 0 && index < _rows.Count)
			ItemsControlSeam.SelectRowOnly(element, _rows[index].Container, _rows[index].Item);
	}

	/// <inheritdoc/>
	public void ToggleSelection(int index)
	{
		if (index >= 0 && index < _rows.Count)
			ItemsControlSeam.ToggleRow(element, _rows[index].Container, _rows[index].Item);
	}

	/// <inheritdoc/>
	public void SelectItems(IReadOnlyList<object> items)
	{
		// The containers of items that arrived are made at the next layout, so the rows are measured after it.
		element.UpdateLayout();
		Invalidate();

		EnsureRows();

		ItemsControlSeam.SelectRows(element, [.. _rows.Where(row => items.Any(item => Equals(item, row.Item)))]);
	}

	private List<(object Key, int Depth)> GetEndingAncestors(int index)
	{
		int nextDepth = index + 1 < _rows.Count ? _rows[index + 1].Depth : 0;
		List<(object Key, int Depth)> ancestors = [];

		// An ancestor ends with this row when the next row is no descendant of it.
		for (int ancestor = _rows[index].ParentRow; ancestor >= 0 && _rows[ancestor].Depth >= nextDepth; ancestor = _rows[ancestor].ParentRow)
			ancestors.Add((ancestor, _rows[ancestor].Depth));

		return ancestors;
	}

	private void EnsureRows()
	{
		if (_isLoaded)
			return;

		ItemsControlSeam.GetTreeRows(element, _rows);
		_isLoaded = true;
	}

	// The row under the pointer and how far down it the pointer is; a pointer above the first row or below the last takes that row at its edge.
	private (int Index, double Fraction) FindRow(double y)
	{
		int nearest = 0;
		double nearestDistance = double.MaxValue;

		for (int index = 0; index < _rows.Count; index++)
		{
			ItemBounds bounds = _rows[index].Bounds;

			double distance =
				y < bounds.Top ? bounds.Top - y
				: y >= bounds.Top + bounds.Height ? y - (bounds.Top + bounds.Height)
				: 0.0;

			if (distance >= nearestDistance)
				continue;

			nearest = index;
			nearestDistance = distance;
		}

		ItemBounds row = _rows[nearest].Bounds;

		return (nearest, row.Height > 0.0 ? Math.Clamp((y - row.Top) / row.Height, 0.0, 1.0) : 0.0);
	}

	// The step of one level and the left edge of the top level, read from the headers the tree draws.
	private (double Step, double RootLeft) GetIndent()
	{
		TreeRow first = _rows[0];

		foreach (TreeRow row in _rows)
		{
			if (row.Depth != first.Depth && row.Bounds.Left != first.Bounds.Left)
			{
				double step = (row.Bounds.Left - first.Bounds.Left) / (row.Depth - first.Depth);

				if (step > 0.0)
					return (step, first.Bounds.Left - (first.Depth * step));
			}
		}

		return (FallbackIndent, first.Bounds.Left - (first.Depth * FallbackIndent));
	}

	// A drop beside a node lands before or after it in the list that holds it, and a drop inside lands at the end of its children or, as the
	// first child, at the start. An item that the list does not hold lands at the end.
	private static int GetInsertIndex(IList? list, TreeRow target, DropPlacementKind placement)
	{
		if (list is null)
			return -1;

		if (placement == DropPlacementKind.FirstChild)
			return 0;

		if (placement == DropPlacementKind.Inside)
			return list.Count;

		int index = target.Item is { } item ? list.IndexOf(item) : -1;

		if (index < 0)
			return list.Count;

		return placement == DropPlacementKind.Before ? index : index + 1;
	}
}
