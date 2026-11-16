#if AVALONIA
namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif
/// <summary>
/// The highlight of the item, the subtree or the control that a drop lands inside, a lookless control.
/// </summary>
/// <remarks>
/// <para>
/// The host places and sizes the highlight over what a drop lands inside. The default template is a border that draws
/// the standard <c>Background</c>, <c>BorderBrush</c>, <c>BorderThickness</c> and <c>CornerRadius</c> of the control,
/// and it names no part. The look is a key of <see cref="DragAndDropResourceKeys"/> or a standard property of the control,
/// and the highlight never takes a pointer event.
/// </para>
/// <para>
/// A template is applied once for each instance, so moving the highlight applies none.
/// </para>
/// </remarks>
public sealed partial class DropHighlight
{
	/// <summary>
	/// The number of times the template of this control was applied, which stays at one while the host moves
	/// the highlight.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }
	private void AttachParts() => TemplateApplyCount++;
}
