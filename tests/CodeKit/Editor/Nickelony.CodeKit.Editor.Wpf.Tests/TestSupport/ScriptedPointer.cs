using System.Windows;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// Plays back a pointer that rests over a point of an element, so a handler that asks an event for the pointer position
/// gets that point without the cursor of the desktop moving.
/// </summary>
/// <remarks>
/// A synthetic <c>MouseEventArgs</c> carries no position, and <c>GetPosition</c> reads the cursor of the desktop. The code
/// under test takes the <see cref="Primitives"/> instead, so the position is the scripted one, in the coordinate space that
/// the handler asks for.
/// </remarks>
internal sealed class ScriptedPointer
{
	// Where an unplaced pointer rests: far outside any element, so a move that the real cursor causes before the test places the pointer
	// reads as not over the element.
	private static readonly Point s_unplaced = new(-100000.0, -100000.0);

	private UIElement? _element;
	private Point _point;

	/// <summary>The call to hand to the element under test.</summary>
	internal PointerPrimitives Primitives => new((_, relativeTo) => GetPosition((UIElement)relativeTo));

	/// <summary>Rests the pointer over a point of an element that lies in a shown window.</summary>
	/// <param name="element">The element that the pointer is over.</param>
	/// <param name="point">The point in the coordinate space of <paramref name="element"/>.</param>
	internal void PlaceOver(UIElement element, Point point)
	{
		_element = element;
		_point = point;
	}

	private Point GetPosition(UIElement relativeTo)
	{
		if (_element is not { } element)
			return s_unplaced;

		return ReferenceEquals(element, relativeTo) ? _point : element.TranslatePoint(_point, relativeTo);
	}
}
