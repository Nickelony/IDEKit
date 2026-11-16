#if AVALONIA
namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else
namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif

/// <summary>
/// A press, move or release of the pointer over a drag source, in the neutral form that the attacher reads.
/// </summary>
/// <param name="X">The horizontal position relative to the source.</param>
/// <param name="Y">The vertical position relative to the source.</param>
/// <param name="Modifiers">The modifier keys held down.</param>
/// <param name="IsPrimaryDown">Whether the primary button is down.</param>
/// <param name="Source">The element the pointer is over, as an object so the attacher names no engine type.</param>
/// <param name="Event">The event data of the pointer, which the Avalonia drag needs to start from the press.</param>
/// <remarks>
/// A pointer event is raised for every move, so the input is a value type.
/// </remarks>
internal readonly record struct SourceInput(double X, double Y, InputModifiers Modifiers, bool IsPrimaryDown, object? Source, object? Event);
