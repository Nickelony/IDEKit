using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Interactivity;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

#else
using System.Windows;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

#endif // AVALONIA

/// <summary>
/// Carries one gesture of the user on a swatch, which a picker above the grid turns into a change of its color.
/// </summary>
public sealed class SwatchActionRequestedEventArgs : RoutedEventArgs
{
	internal SwatchActionRequestedEventArgs(RoutedEvent routedEvent, object source, ColorPalette palette, int index, ColorSwatchActionKind action)
		: base(routedEvent, source)
	{
		Palette = palette;
		Index = index;
		Action = action;
	}

	/// <summary>The palette that the grid shows.</summary>
	public ColorPalette Palette { get; }

	/// <summary>The index of the slot in <see cref="Palette"/>.</summary>
	public int Index { get; }

	/// <summary>What the user did.</summary>
	public ColorSwatchActionKind Action { get; }

	/// <summary>The color of the slot when the gesture was made, or <see langword="null"/> for an empty slot.</summary>
	public ArgbColor? Color => Palette.Slots[Index];
}
