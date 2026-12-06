#if AVALONIA
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif // AVALONIA
/// <summary>
/// Starts the drag of the operating system for a session and reads the drags and drops that arrive at a target.
/// </summary>
/// <remarks>
/// <para>
/// The drag stores the descriptor text under <see cref="DragHub.DescriptorFormatName"/>, the file paths
/// as files and the label or the paths as text, so a target in this process finds the session and another application
/// receives the files. The WPF drag is a modal loop that returns the final effect. The Avalonia drag starts
/// from the pressed event of the pointer and is awaited.
/// </para>
/// <para>
/// A target answers with exactly one effect, because the system applies its own modifier rules to a set of several.
/// The members belong to the UI thread.
/// </para>
/// </remarks>
public static class SystemDrag
{
	/// <summary>Starts the drag of the operating system and waits for its end.</summary>
	/// <param name="source">The element that starts the drag.</param>
	/// <param name="triggerEvent">
	/// The event data of the press that began the drag, which the Avalonia drag needs and the WPF drag ignores;
	/// <see langword="null"/> starts no drag in Avalonia, and an object that is no pointer-pressed event throws there.
	/// </param>
	/// <param name="request">What the coordinator of the source asked for.</param>
	/// <returns>
	/// The effect the system reported; <see cref="TransferEffects.None"/> when no target took the drop.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="source"/> or <paramref name="request"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// In Avalonia, <paramref name="triggerEvent"/> is neither <see langword="null"/> nor the event data of a pointer press.
	/// </exception>
	public static Task<TransferEffects> StartAsync(Element source, object? triggerEvent, SystemDragRequest request)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(request);

		return DragAndDropSeam.StartDragAsync(source, triggerEvent, request);
	}

	/// <summary>
	/// Lets an element take drops of the operating system and reads each event into a <see cref="DropInput"/>.
	/// </summary>
	/// <param name="target">The element that takes the drops, and which the positions are relative to.</param>
	/// <param name="dragOver">
	/// Receives each drag over the element, and returns the single effect to hand back to the system.
	/// </param>
	/// <param name="dragLeave">Called when a drag leaves the element.</param>
	/// <param name="drop">Receives the drop, and returns the single effect to hand back to the system.</param>
	/// <returns>A subscription that takes the handlers off the element and gives its drop setting back.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static IDisposable AttachTarget(Element target, Func<DropInput, TransferEffects> dragOver, Action dragLeave, Func<DropInput, TransferEffects> drop)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(dragOver);
		ArgumentNullException.ThrowIfNull(dragLeave);
		ArgumentNullException.ThrowIfNull(drop);

		return DragAndDropSeam.AttachDropTarget(target, dragOver, dragLeave, drop);
	}
}
