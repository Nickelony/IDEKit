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
	/// Windows reports
	/// AltGr as left Control plus right Alt, the report of a genuine Ctrl+Alt chord, so the method reads what the platform adds to tell them apart.
	/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsGuide.md#altgr-and-auto-repeat">guide</see> owns the detection
	/// rules and what they do on Linux and macOS.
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
