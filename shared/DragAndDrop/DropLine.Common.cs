#if AVALONIA
namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif
/// <summary>The line that shows between which two items a drop lands, a lookless control.</summary>
/// <remarks>
/// <para>
/// The host places and sizes the line along the edge of an item and leaves its height to <see cref="Thickness"/>.
/// The default template is a bar of that thickness filled with the standard <c>Background</c> of the control,
/// and it names no part. The look is a key of <see cref="DragAndDropResourceKeys"/> or a standard property
/// of the control, and the line never takes a pointer event.
/// </para>
/// <para>
/// A template is applied once for each instance, so moving the line applies none.
/// </para>
/// </remarks>
public sealed partial class DropLine
{
	internal const double DefaultThickness = 2.0;

	/// <summary>
	/// The number of times the template of this control was applied, which stays at one while the host moves the line.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }

	private void AttachParts() => TemplateApplyCount++;

	private static bool IsFiniteNonNegative(double value) => double.IsFinite(value) && value >= 0.0;
}
