#if AVALONIAKEYBINDINGS
using PlatformModifierKeys = Avalonia.Input.KeyModifiers;

namespace Nickelony.Toolkit.KeyBindings.Avalonia;

#else
using PlatformModifierKeys = System.Windows.Input.ModifierKeys;

namespace Nickelony.Toolkit.KeyBindings.Wpf;

#endif

public static partial class KeyCodeConversion
{
#if AVALONIAKEYBINDINGS
	private const PlatformModifierKeys PlatformMeta = PlatformModifierKeys.Meta;
#else
	private const PlatformModifierKeys PlatformMeta = PlatformModifierKeys.Windows;
#endif

	private const PlatformModifierKeys DefinedPlatformModifiers =
		PlatformModifierKeys.Alt | PlatformModifierKeys.Control | PlatformModifierKeys.Shift | PlatformMeta;

	/// <summary>Converts the modifier flags of the UI framework to the matching <see cref="KeyModifiers"/> flags.</summary>
	/// <param name="modifiers">The modifier flags of the UI framework to convert.</param>
	/// <returns>The matching modifier flags.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="modifiers"/> sets bits outside the modifier flags that the UI framework defines.
	/// </exception>
	public static KeyModifiers ToKeyModifiers(PlatformModifierKeys modifiers)
	{
		if ((modifiers & ~DefinedPlatformModifiers) != 0)
		{
			throw new ArgumentOutOfRangeException(
				nameof(modifiers),
				modifiers,
				"The modifier flags must be defined modifier flags of the UI framework."
			);
		}

		KeyModifiers result = KeyModifiers.None;

		if ((modifiers & PlatformModifierKeys.Alt) != 0)
			result |= KeyModifiers.Alt;

		if ((modifiers & PlatformModifierKeys.Control) != 0)
			result |= KeyModifiers.Control;

		if ((modifiers & PlatformModifierKeys.Shift) != 0)
			result |= KeyModifiers.Shift;

		if ((modifiers & PlatformMeta) != 0)
			result |= KeyModifiers.Meta;

		return result;
	}
}
