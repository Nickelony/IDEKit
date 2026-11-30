using System.Windows;

namespace Nickelony.Toolkit.NumericUpDown.Wpf;

/// <summary>The call that moves the cursor of the system, which a drag to scrub makes at the edge of the field.</summary>
/// <param name="TrySetCursorPosition">
/// Puts the cursor at a position of the screen, in physical pixels; answers whether the system moved it.
/// </param>
internal sealed record ScrubPrimitives(Func<Point, bool> TrySetCursorPosition)
{
	/// <summary>The call of the system.</summary>
	internal static ScrubPrimitives Default { get; } =
		new(position => CursorPositionInterop.TrySetPosition((int)Math.Round(position.X), (int)Math.Round(position.Y)));
}
