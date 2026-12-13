using System.Windows;
using System.Windows.Input;

namespace Nickelony.CodeKit.Editor.Wpf;

/// <summary>The call that reads the pointer position for a mouse event, which a margin or a ruler asks for.</summary>
/// <param name="GetPosition">
/// Answers the position of the pointer in the coordinate space of an element, for the event that a handler received.
/// The call of the system reads the cursor of the desktop, because a mouse event carries no position.
/// </param>
internal sealed record PointerPrimitives(Func<MouseEventArgs, IInputElement, Point> GetPosition)
{
	/// <summary>The call of the system.</summary>
	internal static PointerPrimitives Default { get; } = new(static (e, relativeTo) => e.GetPosition(relativeTo));
}
