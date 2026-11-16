using System.Collections;

#if AVALONIA
namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else
namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif

/// <summary>Where a drop over an items control lands.</summary>
/// <param name="Position">
/// The placement relative to the item under the pointer; the whole control for a list with no realized item.
/// </param>
/// <param name="Item">The item the placement refers to, or <see langword="null"/> for an empty list.</param>
/// <param name="List">The list that receives the items, or <see langword="null"/> when the control has none.</param>
/// <param name="InsertIndex">
/// The index in <paramref name="List"/> before the removal of moved items where the drop lands, or -1.
/// </param>
/// <remarks>
/// The layout builds a placement for every pointer event, so it is a value type.
/// </remarks>
internal readonly record struct ItemPlacement(DropPosition Position, object? Item, IList? List, int InsertIndex);
