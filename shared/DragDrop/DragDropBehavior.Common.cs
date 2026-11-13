#if AVALONIADRAGDROP
using Element = Avalonia.Controls.Control;
#else
using Element = System.Windows.FrameworkElement;
#endif // AVALONIADRAGDROP

#if AVALONIADRAGDROP

namespace Nickelony.Toolkit.DragDrop.Avalonia;

#else

namespace Nickelony.Toolkit.DragDrop.Wpf;

#endif

/// <summary>
/// Gives any element the drag and drop of the core with attached properties, and a built-in handler for the standard items controls.
/// </summary>
/// <remarks>
/// <para>
/// Set <c>IsDragSource</c> and <c>IsDropTarget</c> on a list box and it reorders its items by drag, with no code and no policy. Two lists exchange
/// items by move, and by copy with the copy key, when a window sets one <c>Hub</c> that both find. A tree list takes its hub in its constructor,
/// so the same hub reaches a list box and a tree list, and a row of one drops on the other under the policies of both.
/// </para>
/// <para>
/// The properties bind, so a view model supplies the policies. A policy decides what is dragged and what is accepted,
/// and the behavior never changes a list itself, so a host with a model or an undo stack sets the hooks of <see cref="ListDropOptions"/>
/// or writes its own <see cref="IDropPolicy"/>. A list that has the keyboard focus also reorders its selected items with Alt+Up and Alt+Down
/// through the same policy.
/// </para>
/// </remarks>
public static partial class DragDropBehavior
{
	/// <summary>
	/// Replaces the attacher of an element by one that starts its drags through a function, so a test drives a drag that a real pointer ends.
	/// </summary>
	/// <param name="element">The element.</param>
	/// <param name="startDrag">Starts the drag of the operating system and returns the effect it reported.</param>
	/// <returns>The new attacher, with the roles that the properties of the element set.</returns>
	internal static DragDropAttacher Attach(Element element, Func<Element, object?, SystemDragRequest, Task<TransferEffects>> startDrag)
	{
		GetAttacher(element)?.Dispose();

		DragDropAttacher attacher = new(element, startDrag);

		SetAttacher(element, attacher);
		attacher.Update();

		return attacher;
	}

	// An element has an attacher while it plays a role, and the attacher takes its subscriptions off when the last role ends.
	private static void Refresh(Element element)
	{
		DragDropAttacher? attacher = GetAttacher(element);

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
			attacher = new DragDropAttacher(element);
			SetAttacher(element, attacher);
		}

		attacher.Update();
	}
}
