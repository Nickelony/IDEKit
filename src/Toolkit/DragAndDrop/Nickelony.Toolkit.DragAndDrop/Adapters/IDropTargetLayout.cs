namespace Nickelony.Toolkit.DragAndDrop.Adapters;

/// <summary>
/// The facts of a target's layout that the drop target coordinator asks for, which the control that owns
/// the geometry supplies.
/// </summary>
/// <remarks>
/// <para>
/// The coordinator refuses a drop on a dragged item or inside one, indicates a subtree and expands a hovered container.
/// Each needs the layout: a list box knows its items by index, a tree view by its containers and a tree list
/// by its controller. A flat list reports a subtree count of one and no descendants.
/// </para>
/// <para>
/// The members belong to the UI thread. Members added after 1.0 arrive as default interface members, so a layout
/// that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IDropTargetLayout
{
	/// <summary>Returns the position of an item in the layout.</summary>
	/// <param name="key">The key of the item.</param>
	/// <returns>The index, or -1 when the item is unknown or not shown.</returns>
	int IndexOf(object key);

	/// <summary>
	/// Returns how many positions an item and its descendants fill,
	/// which a <see cref="DropIndicatorKind.Subtree"/> highlights.
	/// </summary>
	/// <param name="index">The index of the item.</param>
	/// <returns>The count, which is at least one for a known item; zero when the index is out of range.</returns>
	int GetSubtreeCount(int index);

	/// <summary>Tells whether an item is one of the dragged items or lies below one of them.</summary>
	/// <param name="key">The key of the item.</param>
	/// <param name="draggedKeys">The keys of the dragged items.</param>
	bool IsInsideDragged(object key, IReadOnlyList<object> draggedKeys);

	/// <summary>Returns what the zone resolver needs to know of an item.</summary>
	/// <param name="index">The index of the item.</param>
	/// <returns>
	/// The descriptor, which leaves <see cref="DropItemDescriptor.EndingAncestors"/> empty, or <see langword="null"/>
	/// when the index is out of range.
	/// </returns>
	DropItemDescriptor? GetDescriptor(int index);

	/// <summary>Expands an item and completes when its children exist.</summary>
	/// <param name="key">The key of the item.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the expansion; it ends with the coordinator, so a layout that cannot observe it may ignore it.
	/// </param>
	Task ExpandAsync(object key, CancellationToken cancellationToken);
}
