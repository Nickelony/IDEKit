namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// What a source policy sees when a drag may begin: the element that was pressed and the items the control found.
/// </summary>
/// <param name="Source">The element that starts the drag, as an object so the policy names no UI type.</param>
/// <param name="Items">
/// The items the control found, in visual order, such as the selection of an items control or the item that was pressed
/// outside the selection; an element that is no items control offers its data context, or itself when it has none.
/// </param>
public sealed record DragSourceRequest(object Source, IReadOnlyList<object> Items);
