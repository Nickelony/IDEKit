using System.Collections;
#if AVALONIADRAGDROP
using LayoutOrientation = Avalonia.Layout.Orientation;
using Element = Avalonia.Controls.Control;
#else
using LayoutOrientation = System.Windows.Controls.Orientation;
using Element = System.Windows.FrameworkElement;
#endif // AVALONIADRAGDROP

#if AVALONIADRAGDROP

namespace Nickelony.Toolkit.DragDrop.Avalonia;

#else

namespace Nickelony.Toolkit.DragDrop.Wpf;

#endif

/// <summary>The layout of the items of one items control, which turns a pointer position into the place a drop lands.</summary>
/// <param name="element">The control whose items the layout measures.</param>
/// <remarks>
/// <para>
/// A flat list has no descendants and no expandable item, so the layout reports a subtree of one item, no item inside the dragged
/// ones and nothing to expand. The policy judges a drop beside a dragged item, because the move of two items that are not adjacent
/// is a real one. The key of an item is its index in the control, boxed, because two items of a list can be equal.
/// </para>
/// <para>
/// Only realized containers have bounds, so a virtualized list is safe. The members belong to the UI thread.
/// </para>
/// </remarks>
internal sealed class ItemsLayout(Element element) : IDropTargetLayout
{
	private readonly List<ItemBounds> _realized = [];

	/// <summary>Whether the element is a control that holds items.</summary>
	internal bool IsItemsControl => ItemsControlSeam.IsItemsControl(element);

	/// <summary>The list that receives dropped items, or <see langword="null"/> when the control has none.</summary>
	internal IList? List => ItemsControlSeam.GetList(element);

	/// <summary>Whether the items are shown in an order of their own, which a reorder of the list could not keep.</summary>
	internal bool HasOrderedView => ItemsControlSeam.HasOrderedView(element);

	/// <summary>Whether the items are laid out along the horizontal axis.</summary>
	internal bool IsHorizontal =>
		(DragDropBehavior.GetOrientation(element) ?? (ItemsControlSeam.IsHorizontal(element) ? LayoutOrientation.Horizontal : LayoutOrientation.Vertical))
		== LayoutOrientation.Horizontal;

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

	/// <summary>Gets the realized item that the pointer is over.</summary>
	/// <param name="x">The horizontal position relative to the control.</param>
	/// <param name="y">The vertical position relative to the control.</param>
	/// <returns>The bounds of the item, or <see langword="null"/> over no item.</returns>
	internal ItemBounds? FindItemAt(double x, double y)
	{
		ItemsControlSeam.GetRealizedBounds(element, _realized);

		foreach (ItemBounds bounds in _realized)
		{
			if (x >= bounds.Left && x < bounds.Left + bounds.Width && y >= bounds.Top && y < bounds.Top + bounds.Height)
				return bounds;
		}

		return null;
	}

	/// <summary>Turns a pointer position into the place a drop lands.</summary>
	/// <param name="x">The horizontal position relative to the control.</param>
	/// <param name="y">The vertical position relative to the control.</param>
	/// <returns>
	/// The place: before or after the item under the pointer, after the nearest item along the axis when the pointer is over no item, and the whole
	/// control for a list with no realized item.
	/// </returns>
	internal ItemPlacement Locate(double x, double y)
	{
		IList? list = List;
		bool isHorizontal = IsHorizontal;

		ItemsControlSeam.GetRealizedBounds(element, _realized);

		if (_realized.Count == 0)
			return new ItemPlacement(Position: new DropPosition(TargetKey: null, DropPlacementKind.Inside, Level: 0), Item: null, list, InsertIndex: list?.Count ?? -1);

		double pointer = isHorizontal ? x : y;
		ItemBounds nearest = _realized[0];
		double nearestDistance = double.MaxValue;

		foreach (ItemBounds bounds in _realized)
		{
			double start = bounds.GetStart(isHorizontal);
			double end = bounds.GetEnd(isHorizontal);
			double distance = pointer < start ? start - pointer : pointer > end ? pointer - end : 0.0;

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
		DropPosition position = DropZoneCalculator.Resolve(hit, GetDescriptor(nearest.Index, includeClosedAncestors: false), DropZonePolicy.Reorderable);

		object? item = ItemsControlSeam.GetItem(element, nearest.Index);
		int listIndex = GetListIndex(list, item, nearest.Index);

		int insertIndex = GetInsertIndex(list, listIndex, position.Placement);

		return new ItemPlacement(position, item, list, insertIndex);
	}

	/// <summary>Gets the bounds of the item at an index, or <see langword="null"/> while the control has no container for it.</summary>
	/// <param name="index">The index of the item in the control.</param>
	internal ItemBounds? GetBounds(int index) => ItemsControlSeam.GetBounds(element, index);

	/// <summary>Gets the selected items in the order the control shows them.</summary>
	internal IReadOnlyList<object> GetSelectedItems() => ItemsControlSeam.GetSelectedItems(element);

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
