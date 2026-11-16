namespace Nickelony.Toolkit.Windowing;

/// <summary>
/// A rectangle in the physical pixels of the virtual desktop, with the origin at the top-left corner
/// of the primary screen.
/// </summary>
/// <param name="X">
/// The distance of the left edge from the origin; it is negative for a screen to the left of the primary one.
/// </param>
/// <param name="Y">
/// The distance of the top edge from the origin; it is negative for a screen above the primary one.
/// </param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
public readonly record struct WindowBounds(int X, int Y, int Width, int Height)
{
	/// <summary>The position of the right edge, which the pixel to its left is the last of.</summary>
	public int Right => X + Width;

	/// <summary>The position of the bottom edge, which the pixel above it is the last of.</summary>
	public int Bottom => Y + Height;
}
