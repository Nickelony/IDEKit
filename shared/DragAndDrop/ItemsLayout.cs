using System.Collections;
#if AVALONIA
using LayoutOrientation = Avalonia.Layout.Orientation;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else
using LayoutOrientation = System.Windows.Controls.Orientation;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif // AVALONIA

/// <summary>
/// The layout of the items of one items control, which turns a pointer position into the place a drop lands.
/// </summary>
/// <param name="element">The control whose items the layout measures.</param>
/// <remarks>
/// <para>
/// A flat list has no descendants and no expandable item, so the layout reports a subtree
/// of one item, no item inside the dragged ones and nothing to expand. The policy judges a drop beside a dragged item,
/// because the move of two items that are not adjacent is a real one. The key of an item is its index
/// in the control, boxed, because two items of a list can be equal.
/// </para>
/// <para>
/// Only realized containers have bounds, so a virtualized list is safe. The members belong to the UI thread.
/// </para>
/// </remarks>
internal sealed class ItemsLayout(Element element) : IItemsLayout
{
	private readonly List<ItemBounds> _realized = [];

	/// <inheritdoc/>
	public bool IsItemsControl => ItemsControlSeam.IsItemsControl(element);

	/// <inheritdoc/>
	public IList? List => ItemsControlSeam.GetList(element);

	/// <inheritdoc/>
	public bool HasOrderedView => ItemsControlSeam.HasOrderedView(element);

	/// <inheritdoc/>
	public bool IsHorizontal =>
		(
			DragAndDropBehavior.GetOrientation(element)
			?? (ItemsControlSeam.IsHorizontal(element) ? LayoutOrientation.Horizontal : LayoutOrientation.Vertical)
		) == LayoutOrientation.Horizontal;

	/// <summary>The number of items the control shows.</summary>
	internal int ItemCount => ItemsControlSeam.GetItemCount(element);

	/// <inheritdoc/>
	public int IndexOf(object key) => key is int index && index >= 0 && index < ItemCount ? index : -1;

	/// <inheritdoc/>
	public int GetSubtreeCount(int index) => index >= 0 && index < ItemCount ? 1 : 0;

	/// <inheritdoc/>
	public bool IsInsideDragged(object key, IReadOnlyList<object> draggedKeys) => false;

	/// <inheritdoc/>
	public DropItemDescriptor? GetDescriptor(int index, bool includeClosedAncestors) =>
		index >= 0 && index < ItemCount ? new DropItemDescriptor(Key: index, Depth: 0, IsContainer: false, IsExpanded: false) : null;

	/// <inheritdoc/>
	public Task ExpandAsync(object key) => Task.CompletedTask;

	/// <inheritdoc/>
	public void Invalidate()
	{
		// A flat list measures its realized containers at each read, which costs one pass over the visible items.
	}

	/// <inheritdoc/>
	public ItemBounds? FindItemAt(double x, double y)
	{
		ItemsControlSeam.GetRealizedBounds(element, _realized);

		foreach (ItemBounds bounds in _realized)
		{
			if (x >= bounds.Left && x < bounds.Left + bounds.Width && y >= bounds.Top && y < bounds.Top + bounds.Height)
				return bounds;
		}

		return null;
	}

	/// <inheritdoc/>
	/// <returns>
	/// The place: before or after the item under the pointer, after the nearest item along the axis when the pointer
	/// is over no item, and the whole control for a list with no realized item.
	/// </returns>
	/// <remarks>
	/// The place is before or after the item under the pointer, after the nearest item along the axis when the pointer
	/// is over no item, and the whole control for a list with no realized item.
	/// </remarks>
	public ItemPlacement Locate(double x, double y)
	{
		IList? list = List;
		bool isHorizontal = IsHorizontal;

		ItemsControlSeam.GetRealizedBounds(element, _realized);

		if (_realized.Count == 0)
		{
			return new ItemPlacement(
				Position: new DropPosition(TargetKey: null, DropPlacementKind.Inside, Level: 0),
				Item: null,
				list,
				InsertIndex: list?.Count ?? -1
			);
		}

		double pointer = isHorizontal ? x : y;
		ItemBounds nearest = _realized[0];
		double nearestDistance = double.MaxValue;

		foreach (ItemBounds bounds in _realized)
		{
			double start = bounds.GetStart(isHorizontal);
			double end = bounds.GetEnd(isHorizontal);

			double distance =
				pointer < start ? start - pointer
				: pointer > end ? pointer - end
				: 0.0;

			if (distance >= nearestDistance)
				continue;

			nearest = bounds;
			nearestDistance = distance;

			if (distance == 0.0)
				break;
		}

		double extent = isHorizontal ? nearest.Width : nearest.Height;
		double along = Math.Clamp(extent > 0.0 ? (pointer - nearest.GetStart(isHorizontal)) / extent : 0.0, 0.0, 1.0);
		double fraction = isHorizontal && ItemsControlSeam.IsRightToLeft(element) ? 1.0 - along : along;

		DropHit hit = new(ItemIndex: nearest.Index, fraction, Offset: isHorizontal ? y - nearest.Top : x - nearest.Left, SegmentIndex: -1);

		DropPosition position = DropZoneCalculator.Resolve(
			hit,
			GetDescriptor(nearest.Index, includeClosedAncestors: false),
			DropZonePolicy.Reorderable
		);

		object? item = ItemsControlSeam.GetItem(element, nearest.Index);
		int listIndex = GetListIndex(list, item, nearest.Index);

		int insertIndex = GetInsertIndex(list, listIndex, position.Placement);

		return new ItemPlacement(position, item, list, insertIndex);
	}

	/// <inheritdoc/>
	public ItemBounds? GetBounds(int index) => ItemsControlSeam.GetBounds(element, index);

	/// <inheritdoc/>
	public ItemBounds? GetHighlightBounds(int index, int count) => GetBounds(index);

	/// <inheritdoc/>
	public double GetLevelOffset(int index, int level) => 0.0;

	/// <inheritdoc/>
	public object? GetItem(int index) => ItemsControlSeam.GetItem(element, index);

	/// <inheritdoc/>
	public IList? GetListOf(object item) => List is { } list && list.Contains(item) ? list : null;

	/// <inheritdoc/>
	public IReadOnlyList<object> GetSelectedItems() => ItemsControlSeam.GetSelectedItems(element);

	/// <inheritdoc/>
	public bool IsSelected(int index) => ItemsControlSeam.IsSelected(element, index);

	/// <inheritdoc/>
	public void SelectOnly(int index) => ItemsControlSeam.SelectOnly(element, index);

	/// <inheritdoc/>
	public void ToggleSelection(int index) => ItemsControlSeam.ToggleSelection(element, index);

	/// <inheritdoc/>
	public void SelectItems(IReadOnlyList<object> items) => ItemsControlSeam.SelectItems(element, items);

	// A drop beside an item lands before or after it in the list, and at the end of the list for an item the list does not hold.
	private static int GetInsertIndex(IList? list, int listIndex, DropPlacementKind placement)
	{
		if (list is null)
			return -1;

		if (listIndex < 0)
			return list.Count;

		return placement == DropPlacementKind.Before ? listIndex : listIndex + 1;
	}

	// The index of an item in the list that receives items. A filtered view numbers its items apart from the list, so the index of the container is
	// trusted only while the list holds the same item there.
	private static int GetListIndex(IList? list, object? item, int containerIndex)
	{
		if (list is null || item is null)
			return -1;

		return containerIndex < list.Count && Equals(list[containerIndex], item) ? containerIndex : list.IndexOf(item);
	}
}
