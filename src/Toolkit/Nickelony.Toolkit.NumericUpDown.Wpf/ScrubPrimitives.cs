using System.Windows;

namespace Nickelony.Toolkit.NumericUpDown.Wpf;

/// <summary>The call that moves the cursor of the system, which a drag to scrub makes at the edge of the field.</summary>
/// <param name="TrySetCursorPosition">
/// Puts the cursor at a position of the screen, in physical pixels; answers where the cursor stands afterwards, or
/// <see langword="null"/> when the system could not move it. The answer differs from the position when the system clamped a position
/// that lies off every monitor.
/// </param>
internal sealed record ScrubPrimitives(Func<Point, Point?> TrySetCursorPosition)
{
	/// <summary>The call of the system.</summary>
	internal static ScrubPrimitives Default { get; } =
		new(position => CursorPositionInterop.SetPosition((int)Math.Round(position.X), (int)Math.Round(position.Y)));
}
