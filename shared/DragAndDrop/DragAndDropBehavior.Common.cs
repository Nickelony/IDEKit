#if AVALONIA
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif // AVALONIA

/// <summary>
/// Gives any element the drag and drop of the core with attached properties, and a built-in handler for the standard
/// items controls.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Set <c>IsDragSource</c> and <c>IsDropTarget</c> on a list box, and it reorders its items by drag, with no code
/// and no policy.
/// </description>
/// </item>
/// <item>
/// <description>
/// Two lists exchange items by move, or by copy with the copy key, when a window sets one <c>Hub</c> that both find.
/// </description>
/// </item>
/// <item>
/// <description>
/// A tree list takes its hub in its constructor, so one hub reaches both kinds of list, and a row of either drops
/// on the other under both policies.
/// </description>
/// </item>
/// <item><description>The properties bind, so a view model supplies the policies.</description></item>
/// <item>
/// <description>
/// A policy decides what is dragged and accepted, and the behavior never changes a list itself, so a host with a model
/// or an undo stack sets the hooks of <see cref="ListDropOptions"/> or writes its own <see cref="IDropPolicy"/>.
/// </description>
/// </item>
/// </list>
/// </remarks>
public static partial class DragAndDropBehavior
{
	/// <summary>
	/// Replaces the attacher of an element by one that starts its drags through a function, so a test drives a drag
	/// that a real pointer ends.
	/// </summary>
	/// <param name="element">The element.</param>
	/// <param name="startDragAsync">Starts the drag of the operating system and returns the effect it reported.</param>
	/// <returns>The new attacher, with the roles that the properties of the element set.</returns>
	internal static DragAndDropAttacher Attach(Element element, Func<Element, object?, SystemDragRequest, Task<TransferEffects>> startDragAsync)
	{
		GetAttacher(element)?.Dispose();

		DragAndDropAttacher attacher = new(element, startDragAsync);

		SetAttacher(element, attacher);
		attacher.Update();

		return attacher;
	}

	// An element has an attacher while it plays a role, and the attacher takes its subscriptions off when the last role ends.
	private static void Refresh(Element element)
	{
		DragAndDropAttacher? attacher = GetAttacher(element);

		if (!GetIsDragSource(element) && !GetIsDropTarget(element))
		{
			if (attacher is null)
				return;

			attacher.Dispose();
			SetAttacher(element, null);

			return;
		}

		if (attacher is null)
		{
			attacher = new DragAndDropAttacher(element);
			SetAttacher(element, attacher);
		}

		attacher.Update();
	}
}
