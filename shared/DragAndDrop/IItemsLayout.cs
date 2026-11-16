using System.Collections;

#if AVALONIA
namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else
namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif

/// <summary>
/// The facts of an items control that the attacher and the indicator ask for: where a pointer lands, where an item
/// is and what is selected.
/// </summary>
/// <remarks>
/// <para>
/// A flat list and a tree implement it over their own containers, so the attacher
/// has one flow for both. The key of a position is the index of a row of the layout, boxed, because two items
/// can be equal.
/// </para>
/// <para>
/// The members belong to the UI thread.
/// </para>
/// </remarks>
internal interface IItemsLayout : IDropTargetLayout
{
	/// <summary>Whether the element is a control that holds items.</summary>
	bool IsItemsControl { get; }

	/// <summary>
	/// The list that receives dropped items at the top level, or <see langword="null"/> when the control has none.
	/// </summary>
	IList? List { get; }

	/// <summary>
	/// Whether the items are shown in an order of their own, which a reorder of the list could not keep.
	/// </summary>
	bool HasOrderedView { get; }

	/// <summary>Whether the items are laid out along the horizontal axis.</summary>
	bool IsHorizontal { get; }

	/// <summary>Forgets the rows that the layout measured, so the next read measures them again.</summary>
	/// <remarks>
	/// The attacher calls it at the start of each pointer, drag or key event, which then reads the rows once.
	/// </remarks>
	void Invalidate();

	/// <summary>Returns the row under the pointer, or <see langword="null"/> over none.</summary>
	/// <param name="x">The horizontal position relative to the control.</param>
	/// <param name="y">The vertical position relative to the control.</param>
	ItemBounds? FindItemAt(double x, double y);

	/// <summary>Turns a pointer position into the place a drop lands.</summary>
	/// <param name="x">The horizontal position relative to the control.</param>
	/// <param name="y">The vertical position relative to the control.</param>
	ItemPlacement Locate(double x, double y);

	/// <summary>Returns the bounds of the row at an index, which a line is placed against.</summary>
	/// <param name="index">The index of the row.</param>
	ItemBounds? GetBounds(int index);

	/// <summary>Returns the bounds of the rows that a highlight covers.</summary>
	/// <param name="index">The index of the first row.</param>
	/// <param name="count">The number of rows, which is at least one.</param>
	ItemBounds? GetHighlightBounds(int index, int count);

	/// <summary>
	/// Returns how far a line at a level sits from the start of a row, which is negative for a level shallower
	/// than the row.
	/// </summary>
	/// <param name="index">The index of the row.</param>
	/// <param name="level">The level at which the dropped items appear.</param>
	double GetLevelOffset(int index, int level);

	/// <summary>Returns the item of the row at an index, or <see langword="null"/> when there is none.</summary>
	/// <param name="index">The index of the row.</param>
	object? GetItem(int index);

	/// <summary>
	/// Returns the list that holds an item, or <see langword="null"/> when no list the layout knows holds it.
	/// </summary>
	/// <param name="item">The item.</param>
	IList? GetListOf(object item);

	/// <summary>Returns the selected items in the order the control shows them.</summary>
	IReadOnlyList<object> GetSelectedItems();

	/// <summary>Tells whether the row at an index is selected.</summary>
	/// <param name="index">The index of the row.</param>
	bool IsSelected(int index);

	/// <summary>Selects the row at an index and nothing else.</summary>
	/// <param name="index">The index of the row.</param>
	void SelectOnly(int index);

	/// <summary>Toggles the selection of the row at an index.</summary>
	/// <param name="index">The index of the row.</param>
	void ToggleSelection(int index);

	/// <summary>Selects the rows of items and nothing else.</summary>
	/// <param name="items">The items.</param>
	void SelectItems(IReadOnlyList<object> items);
}
