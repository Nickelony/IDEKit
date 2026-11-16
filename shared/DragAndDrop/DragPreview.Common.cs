#if AVALONIA
namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif
/// <summary>
/// The preview that follows the pointer during a drag, a lookless content control whose content
/// is a <see cref="DragPreviewModel"/>.
/// </summary>
/// <remarks>
/// <para>
/// The default template is a border around the content, and it names no part.
/// The content template of the default theme draws the label of the model; a host sets <c>ContentTemplate</c>
/// to draw the dragged items instead. The look is a key of <see cref="DragAndDropResourceKeys"/> or a standard property
/// of the control, and the preview never takes a pointer event.
/// </para>
/// <para>
/// The preview is created once for each drag, so the pointer moving applies no template.
/// </para>
/// </remarks>
public sealed partial class DragPreview
{
	/// <summary>
	/// The number of times the template of this control was applied, which stays at one while the pointer moves.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }
	private void AttachParts() => TemplateApplyCount++;
}
