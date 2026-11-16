#if AVALONIA
namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif
/// <summary>
/// The text beside the pointer during a drag, such as the hint of a policy or the reason a drop is refused,
/// a lookless control.
/// </summary>
/// <remarks>
/// <para>
/// The host places the hint beside the pointer and sets its <see cref="Text"/>. The default template is a border
/// around a text block, and it names no part. The look is a key of <see cref="DragAndDropResourceKeys"/> or a standard
/// property of the control, and the hint never takes a pointer event.
/// </para>
/// <para>
/// <see cref="DropEffect"/> is the state of the control: WPF templates trigger
/// on the property, and Avalonia themes select the pseudo-classes <c>:move</c>, <c>:copy</c> and <c>:link</c>,
/// none of them for <see cref="TransferEffects.None"/>. The default theme looks the same in every state, so a host
/// that wants a copy hint of its own adds a trigger or a selector for one state.
/// </para>
/// <para>
/// A template is applied once for each instance, so a new text applies none.
/// </para>
/// </remarks>
public sealed partial class DropHint
{
	/// <summary>
	/// The number of times the template of this control was applied, which stays at one while the host changes
	/// the text.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }

	private void AttachParts() => TemplateApplyCount++;

	private static bool IsDropEffect(TransferEffects value) => (value & ~(TransferEffects.Move | TransferEffects.Copy | TransferEffects.Link)) == 0;
}
