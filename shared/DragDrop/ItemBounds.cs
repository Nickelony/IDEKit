#if AVALONIADRAGDROP
namespace Nickelony.Toolkit.DragDrop.Avalonia;
#else
namespace Nickelony.Toolkit.DragDrop.Wpf;
#endif

/// <summary>Where one realized item of an items control sits, relative to the control.</summary>
/// <param name="Index">The index of the item in the control.</param>
/// <param name="Left">The distance from the left edge of the control to the left edge of the item.</param>
/// <param name="Top">The distance from the top edge of the control to the top edge of the item.</param>
/// <param name="Width">The width of the item.</param>
/// <param name="Height">The height of the item.</param>
/// <remarks>
/// The seam measures bounds for every pointer event, so the record is a value type.
/// </remarks>
internal readonly record struct ItemBounds(int Index, double Left, double Top, double Width, double Height)
{
	/// <summary>The distance from the start edge of the control to the end edge of the item along an axis.</summary>
	/// <param name="isHorizontal">Whether the axis is the horizontal one.</param>
	internal double GetEnd(bool isHorizontal) => isHorizontal ? Left + Width : Top + Height;

	/// <summary>The distance from the start edge of the control to the start edge of the item along an axis.</summary>
	/// <param name="isHorizontal">Whether the axis is the horizontal one.</param>
	internal double GetStart(bool isHorizontal) => isHorizontal ? Left : Top;
}
