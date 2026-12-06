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
		Color = palette.Slots[index];
	}

	/// <summary>The palette that the grid shows.</summary>
	public ColorPalette Palette { get; }

	/// <summary>The index of the slot in <see cref="Palette"/>.</summary>
	public int Index { get; }

	/// <summary>What the user did.</summary>
	public ColorSwatchActionKind Action { get; }

	/// <summary>The color of the slot when the gesture was made, or <see langword="null"/> for an empty slot.</summary>
	/// <remarks>
	/// The color is a snapshot taken when the args were created, so a handler that changes the palette does not change
	/// what the handlers after it, or a closure that kept the args, read.
	/// </remarks>
	public ArgbColor? Color { get; }
}
