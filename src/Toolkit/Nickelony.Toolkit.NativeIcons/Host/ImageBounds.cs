using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.NativeIcons.Platform;

/// <summary>The <c>NSRect</c> of AppKit: an origin and a size, in four doubles.</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct ImageBounds(double x, double y, double width, double height)
{
	internal readonly double _x = x;
	internal readonly double _y = y;
	internal readonly double _width = width;
	internal readonly double _height = height;

	/// <summary>The rectangle that AppKit reads as the whole image when it is the source of a draw.</summary>
	internal static ImageBounds WholeImage => default;

	/// <summary>A rectangle from the origin to a size.</summary>
	internal static ImageBounds Square(double edge) => new(x: 0, y: 0, width: edge, height: edge);
}
