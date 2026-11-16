using Avalonia.Input;
using AvaloniaKeyModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.Toolkit.KeyBindings.Avalonia;

/// <summary>Converts Avalonia key events to <see cref="KeyStroke"/> and <see cref="KeyPress"/> values.</summary>
/// <remarks>
/// <para>
/// The key is read from <see cref="KeyEventArgs.Key"/> and the modifiers from <see cref="KeyEventArgs.KeyModifiers"/>.
/// <see cref="KeyEventArgs.Key"/> is the layout-resolved virtual key, so a binding by character
/// follows the active keyboard layout. <see cref="ToKeyStroke"/> returns <see langword="null"/> for IME-processed
/// and dead-character events and for keys that cannot be bound, and <see cref="ToKeyPress"/> adds the place
/// that <see cref="KeyEventArgs.PhysicalKey"/> names.
/// </para>
/// <para>
/// The conversion does not inspect AltGr;
/// <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> applies that filter for hosts that dispatch
/// the converted stroke, and <see cref="IsAltGr"/> owns the detection.
/// </para>
/// </remarks>
public static class KeyEventArgsExtensions
{
	// Avalonia resolves the base virtual key itself and never raises Key.System for an Alt-combined key,
	// so this conversion needs no system-key normalization.

	/// <summary>Creates a <see cref="KeyStroke"/> from an Avalonia key event.</summary>
	/// <param name="e">The Avalonia key event whose key and modifier keys are read.</param>
	/// <returns>The key stroke, or <see langword="null"/> when the event does not describe a bindable stroke.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="e"/> is <see langword="null"/>.</exception>
	public static KeyStroke? ToKeyStroke(this KeyEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(e);

		if (e.Key is Key.ImeProcessed or Key.DeadCharProcessed)
			return null;

		var keyCode = KeyCodeConversion.ToKeyCode(e.Key);

		if (keyCode is null)
			return null;

		return new KeyStroke(keyCode.Value, KeyCodeConversion.ToKeyModifiers(e.KeyModifiers));
	}

	/// <summary>
	/// Creates a <see cref="KeyPress"/> from an Avalonia key event, which carries the key of the event and the place
	/// that the key sits at.
	/// </summary>
	/// <param name="e">The Avalonia key event whose key, physical key and modifier keys are read.</param>
	/// <returns>
	/// The key press, or <see langword="null"/> for a press of a modifier alone and for a key that has neither a key
	/// of the model nor a place.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="e"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <see cref="KeyEventArgs.PhysicalKey"/> follows the W3C codes and does not depend
	/// on the layout, and a platform that cannot tell reports <see cref="PhysicalKey.None"/>, which names no place.
	/// An IME-processed or dead-character event has no key of the model, so its press keeps the place
	/// alone and a binding by position can still name it. The conversion does not inspect AltGr or the processing
	/// of an input method; <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> applies those filters for hosts
	/// that dispatch the converted press.
	/// </remarks>
	public static KeyPress? ToKeyPress(this KeyEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(e);

		KeyCode? character = e.Key is Key.ImeProcessed or Key.DeadCharProcessed ? null : KeyCodeConversion.ToKeyCode(e.Key);
		KeyCode? position = PhysicalKeyConversion.ToPosition(e.PhysicalKey);

		if (character is null && position is null)
			return null;

		return new KeyPress(character, position, KeyCodeConversion.ToKeyModifiers(e.KeyModifiers));
	}

	/// <summary>
	/// Determines whether a key event is an AltGr stroke, the press of a key that types a character under the AltGr
	/// level of the layout.
	/// </summary>
	/// <param name="e">The Avalonia key event to inspect.</param>
	/// <returns>
	/// <see langword="true"/> when the event is an AltGr stroke; otherwise, <see langword="false"/>, always on Linux
	/// and macOS.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="e"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Windows reports AltGr as left Control plus right Alt,
	/// the report of a genuine Ctrl+Alt chord, so the method reads what the platform adds to tell them apart. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsHostingGuide.md#altgr-and-auto-repeat">guide</see>
	/// owns the detection rules and what they do on Linux and macOS.
	/// </remarks>
	public static bool IsAltGr(this KeyEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(e);

		const AvaloniaKeyModifiers controlAndAlt = AvaloniaKeyModifiers.Control | AvaloniaKeyModifiers.Alt;

		return OperatingSystem.IsWindows() && (e.KeyModifiers & controlAndAlt) == controlAndAlt && IsPrintable(e.KeySymbol);
	}

	private static bool IsPrintable(string? keySymbol)
	{
		if (string.IsNullOrEmpty(keySymbol))
			return false;

		foreach (char character in keySymbol)
		{
			if (char.IsControl(character) || char.IsWhiteSpace(character))
				return false;
		}

		return true;
	}
}
