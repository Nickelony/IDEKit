namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// What a source policy sees when a drag may begin: the element that was pressed and the items the control found.
/// </summary>
/// <param name="Source">The element that starts the drag, as an object so the policy names no UI type.</param>
/// <param name="Items">
/// The items the control found, in visual order; a control with no selection offers its data context.
/// </param>
public sealed record DragSourceRequest(object Source, IReadOnlyList<object> Items);
