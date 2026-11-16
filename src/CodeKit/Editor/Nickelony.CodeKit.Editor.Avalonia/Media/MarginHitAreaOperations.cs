using Avalonia;
using Avalonia.Media;

namespace Nickelony.CodeKit.Editor.Avalonia.Media;

/// <summary>Gives an Avalonia margin a hit area over its whole strip.</summary>
/// <remarks>
/// <para>
/// Avalonia hit-tests a control against the geometry it paints, so a margin that paints only its markers or chevrons
/// misses the rows without one.
/// </para>
/// <para>
/// A transparent fill over the whole bounds makes the entire strip reachable.
/// </para>
/// </remarks>
internal static class MarginHitAreaOperations
{
	/// <summary>Fills the bounds of a margin with a transparent brush, when the margin has a size to fill.</summary>
	/// <param name="context">The context the margin draws into.</param>
	/// <param name="size">The size of the margin.</param>
	internal static void Fill(DrawingContext context, Size size)
	{
		if (size.Width > 0.0 && size.Height > 0.0)
			context.FillRectangle(Brushes.Transparent, new Rect(size));
	}
}
