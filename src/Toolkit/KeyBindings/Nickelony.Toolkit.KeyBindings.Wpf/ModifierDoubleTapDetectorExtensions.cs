using System.Windows.Input;

namespace Nickelony.Toolkit.KeyBindings.Wpf;

/// <summary>Feeds WPF key events to a <see cref="ModifierDoubleTapDetector"/>.</summary>
public static class ModifierDoubleTapDetectorExtensions
{
	/// <summary>Tells the detector that a key went down.</summary>
	/// <param name="detector">The detector to feed.</param>
	/// <param name="e">
	/// The WPF key-down event. A modifier key starts a tap, and any other key ends the tap in progress.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="detector"/> or <paramref name="e"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// Pass every key-down event of the control that routes the keys, whether or not another handler marked it handled,
	/// because a key that something else consumed still came between the two taps. The press of a mouse
	/// button reaches the detector through <see cref="ModifierDoubleTapDetector.HandleOtherInput"/>.
	/// The key is the one that <see cref="KeyEventArgsExtensions.GetPressedKey"/> names, so a modifier pressed
	/// while the accent of a dead key is pending still starts a tap.
	/// </remarks>
	public static void HandleKeyDown(this ModifierDoubleTapDetector detector, KeyEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(detector);
		ArgumentNullException.ThrowIfNull(e);

		detector.HandleHeldModifiers(KeyCodeConversion.ToKeyModifiers(e.KeyboardDevice.Modifiers));

		if (KeyCodeConversion.ToModifier(e.GetPressedKey()) is { } modifier)
			detector.HandleModifierDown(modifier);
		else
			detector.HandleOtherInput();
	}

	/// <summary>Tells the detector that a key went up.</summary>
	/// <param name="detector">The detector to feed.</param>
	/// <param name="e">The WPF key-up event.</param>
	/// <returns>
	/// The stroke of the double tap when the release of a modifier completes one; otherwise, <see langword="null"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="detector"/> or <paramref name="e"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The host dispatches the stroke through its <see cref="IKeyBindingDispatcher"/>
	/// like any other, and marks nothing handled, because a modifier release has no default action to stop.
	/// </remarks>
	public static KeyStroke? HandleKeyUp(this ModifierDoubleTapDetector detector, KeyEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(detector);
		ArgumentNullException.ThrowIfNull(e);

		KeyStroke? doubleTap = KeyCodeConversion.ToModifier(e.GetPressedKey()) is { } modifier
			? detector.HandleModifierUp(modifier)
			: null;

		detector.HandleHeldModifiers(KeyCodeConversion.ToKeyModifiers(e.KeyboardDevice.Modifiers));

		return doubleTap;
	}
}
