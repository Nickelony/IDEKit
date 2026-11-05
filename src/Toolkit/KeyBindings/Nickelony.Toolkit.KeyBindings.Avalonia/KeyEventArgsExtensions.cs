using Avalonia.Input;
using AvaloniaKeyModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.Toolkit.KeyBindings.Avalonia;

/// <summary>Converts Avalonia key events to <see cref="KeyStroke"/> values.</summary>
/// <remarks>
/// <para>
/// The key is read from <see cref="KeyEventArgs.Key"/> and the modifiers from <see cref="KeyEventArgs.KeyModifiers"/>.
/// <see cref="KeyEventArgs.Key"/> is the layout-resolved virtual key, so a binding follows the active keyboard layout.
/// IME-processed and dead-character events, and keys that cannot be bound, return <see langword="null"/>.
/// </para>
/// <para>
/// The conversion does not inspect AltGr; <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> applies that filter for hosts that dispatch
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
	/// Determines whether a key event is an AltGr stroke, the press of a key that types a character under the AltGr level of the layout.
	/// </summary>
	/// <param name="e">The Avalonia key event to inspect.</param>
	/// <returns><see langword="true"/> when the event is an AltGr stroke; otherwise, <see langword="false"/>, always on Linux and macOS.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="e"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Windows sends AltGr as a left Control press followed by the right Alt key,
	/// and Avalonia reports the pair as Control and Alt in <see cref="KeyEventArgs.KeyModifiers"/>, the same report as a genuine Ctrl+Alt chord.
	/// The layout tells them apart, because Avalonia fills <see cref="KeyEventArgs.KeySymbol"/> with the character that the layout types
	/// under the held modifiers. A stroke is AltGr when it reports both modifiers and a printable symbol; an empty, whitespace or control symbol
	/// does not count. A Ctrl+Alt chord on a key with no AltGr character, such as an F-key, carries no symbol, and so does every key of a layout
	/// without an AltGr level, such as the US layout. On a layout that has AltGr, Windows reads left Ctrl plus left Alt as AltGr too, and the method
	/// does the same.
	/// </para>
	/// <para>
	/// The method returns <see langword="false"/> on Linux and macOS. The X11 and Wayland backends leave the level-three modifier
	/// of AltGr out of <see cref="KeyEventArgs.KeyModifiers"/>, so an AltGr press never arrives as Ctrl+Alt there, and the macOS backend reads
	/// the symbol without the Control key, so a printable symbol would mark a genuine Ctrl+Option chord as AltGr. This follows the Avalonia sources
	/// of those backends and has not been run on those systems.
	/// </para>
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
