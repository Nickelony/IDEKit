#if AVALONIA
namespace Nickelony.Toolkit.TreeList.Avalonia;

#else

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif
/// <summary>A pointer event of the toolkit in the neutral form that the view reads.</summary>
/// <param name="X">The horizontal position relative to the list, in device-independent units.</param>
/// <param name="Y">The vertical position relative to the list, in device-independent units.</param>
/// <param name="Modifiers">The modifier keys held down.</param>
/// <param name="IsPrimary">Whether the primary button is the one that changed or is down.</param>
/// <param name="ClickCount">The number of clicks of a press: 2 for the second click of a double click.</param>
/// <param name="Source">The event data of the toolkit, which the seam needs again to start a drag.</param>
internal readonly record struct TreeListPointerInput(double X, double Y, InputModifiers Modifiers, bool IsPrimary, int ClickCount, object? Source);

/// <summary>A key press or typed text of the toolkit in the neutral form that the view reads.</summary>
/// <param name="Key">The key of the keyboard model, or <see langword="null"/> when the press maps to none.</param>
/// <param name="Text">The typed text of a text input, or <see langword="null"/> for a key press.</param>
/// <param name="Modifiers">The modifier keys held down.</param>
internal readonly record struct TreeListKeyInput(TreeListKeyKind? Key, string? Text, InputModifiers Modifiers);

/// <summary>A key of the inline rename box that the view reacts to.</summary>
internal enum TreeListEditBoxKind
{
	/// <summary>Enter commits the name.</summary>
	Enter = 0,

	/// <summary>Escape cancels the edit.</summary>
	Escape = 1,

	/// <summary>F2 moves the selection to the next part of the name.</summary>
	CycleSelection = 2,
}
