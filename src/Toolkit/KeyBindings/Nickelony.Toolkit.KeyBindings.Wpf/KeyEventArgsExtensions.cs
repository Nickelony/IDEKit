using System.Windows.Input;
using System.Windows.Interop;

namespace Nickelony.Toolkit.KeyBindings.Wpf;

/// <summary>Converts WPF key events to <see cref="KeyStroke"/> and <see cref="KeyPress"/> values.</summary>
public static class KeyEventArgsExtensions
{
	/// <summary>Creates a <see cref="KeyStroke"/> from a WPF key event.</summary>
	/// <param name="e">The WPF key event whose key and currently pressed modifier keys are read.</param>
	/// <returns>The key stroke, or <see langword="null"/> when the event does not describe a bindable stroke.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="e"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <see cref="Key.System"/> is normalized to <see cref="KeyEventArgs.SystemKey"/>,
	/// and modifiers are read from the event's keyboard device rather than the global <see cref="Keyboard.Modifiers"/>.
	/// IME and dead-character events, modifier-only key events, and keys that cannot be bound
	/// return <see langword="null"/>.
	/// </para>
	/// <para>
	/// The conversion does not inspect <see cref="KeyEventArgs.IsRepeat"/> or AltGr;
	/// <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> applies
	/// those filters for hosts that dispatch the converted stroke, and <see cref="IsAltGr"/> owns the AltGr detection.
	/// <see cref="ToKeyPress"/> reads the same event as a key press.
	/// </para>
	/// </remarks>
	public static KeyStroke? ToKeyStroke(this KeyEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(e);

		Key key = e.Key == Key.System ? e.SystemKey : e.Key;

		if (key is Key.ImeProcessed or Key.DeadCharProcessed)
			return null;

		var keyCode = KeyCodeConversion.ToKeyCode(key);

		if (keyCode is null)
			return null;

		return new KeyStroke(keyCode.Value, ReadModifiers(e.KeyboardDevice));
	}

	/// <summary>
	/// Creates a <see cref="KeyPress"/> from a WPF key event, which carries the key of the event and the place
	/// that the key sits at.
	/// </summary>
	/// <param name="e">The WPF key event whose key, scan code and currently pressed modifier keys are read.</param>
	/// <returns>
	/// The key press, or <see langword="null"/> for a press of a modifier alone and for a key that has neither a key
	/// of the model nor a place.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="e"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The place comes from the scan
	/// code of the press, which WPF does not report: the reader takes it from the keyboard message that WPF is routing,
	/// and for an event that no key message started, it derives it from the virtual key under the layout of the thread.
	/// A key that an input method or a dead key processed has no key of the model, so its press keeps the place alone,
	/// taken from <see cref="KeyEventArgs.ImeProcessedKey"/> or <see cref="KeyEventArgs.DeadCharProcessedKey"/>,
	/// and a binding by position can still name it. A host that binds
	/// a character on a dead key sets <see cref="KeyDownHandlingOptions.MatchDeadKeyByCharacter"/>,
	/// and <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> then reads the press with that key too.
	/// </para>
	/// <para>
	/// The conversion does not inspect <see cref="KeyEventArgs.IsRepeat"/>, AltGr or the processing of an input method;
	/// <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> applies those filters for hosts that dispatch
	/// the converted press.
	/// </para>
	/// </remarks>
	public static KeyPress? ToKeyPress(this KeyEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(e);
		return ReadKeyPress(e, ComponentDispatcher.CurrentKeyboardMessage, KeyboardLayoutPrimitives.Windows);
	}

	internal static KeyPress? ReadKeyPress(KeyEventArgs e, MSG message, KeyboardLayoutPrimitives primitives)
	{
		Key key = e.Key == Key.System ? e.SystemKey : e.Key;

		KeyCode? character = key is Key.ImeProcessed or Key.DeadCharProcessed ? null : KeyCodeConversion.ToKeyCode(key);
		KeyCode? position = KeyPositionReader.GetPosition(GetPlaceKey(e), message, primitives);

		return character is null && position is null ? null : new KeyPress(character, position, ReadModifiers(e.KeyboardDevice));
	}

	/// <summary>
	/// Determines whether a key event is an AltGr stroke, the right Alt key acting as a character-level modifier.
	/// </summary>
	/// <param name="e">The WPF key event to inspect.</param>
	/// <returns><see langword="true"/> when the event is an AltGr stroke; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="e"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Windows reports AltGr as left Control plus right Alt, the report of a genuine Ctrl+Alt chord.
	/// <see cref="KeyBindingDispatcherExtensions.HandleKeyDown"/> drops
	/// an AltGr stroke by default, and <see cref="KeyDownHandlingOptions.IgnoreAltGr"/> turns the filter off. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/KeyBindingsHostingGuide.md#altgr-and-auto-repeat">guide</see>
	/// owns the detection rules.
	/// </remarks>
	public static bool IsAltGr(this KeyEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(e);

		KeyboardDevice keyboardDevice = e.KeyboardDevice;

		return IsCharacterProducingKey(GetPlaceKey(e)) && keyboardDevice.IsKeyDown(Key.RightAlt) && keyboardDevice.IsKeyDown(Key.LeftCtrl);
	}

	/// <summary>
	/// Reads the key that a press is of: the key of the event, or the key that an input method or a dead key processed.
	/// </summary>
	private static Key GetPlaceKey(KeyEventArgs e)
	{
		return e.Key switch
		{
			Key.System => e.SystemKey,
			Key.ImeProcessed => e.ImeProcessedKey,
			Key.DeadCharProcessed => e.DeadCharProcessedKey,
			_ => e.Key,
		};
	}

	/// <summary>
	/// Determines whether a key types a character on a standard layout: a letter, a main-row digit, or an OEM
	/// punctuation key.
	/// </summary>
	/// <param name="key">The key to test.</param>
	/// <returns><see langword="true"/> when the key types a character; otherwise, <see langword="false"/>.</returns>
	private static bool IsCharacterProducingKey(Key key)
	{
		return key
			is (>= Key.A and <= Key.Z)
				or (>= Key.D0 and <= Key.D9)
				or Key.OemPlus
				or Key.OemComma
				or Key.OemMinus
				or Key.OemPeriod
				or Key.OemQuestion
				or Key.OemTilde
				or Key.OemOpenBrackets
				or Key.OemPipe
				or Key.OemCloseBrackets
				or Key.OemQuotes
				or Key.Oem8
				or Key.OemBackslash
				or Key.OemClear;
	}

	/// <summary>
	/// Reads the modifier keys a keyboard device reports, mapping the Control, Shift, Alt, and Meta flags
	/// through the shared <see cref="KeyCodeConversion"/> authority.
	/// </summary>
	/// <param name="keyboardDevice">The keyboard device to read.</param>
	/// <returns>The modifier flags held with the event.</returns>
	internal static KeyModifiers ReadModifiers(KeyboardDevice keyboardDevice)
	{
		var modifiers = KeyCodeConversion.ToKeyModifiers(keyboardDevice.Modifiers);

		// WPF's KeyboardDevice.Modifiers does not report the Windows key, so the Meta flag is the one modifier
		// the shared authority cannot supply and is added explicitly.
		if (keyboardDevice.IsKeyDown(Key.LWin) || keyboardDevice.IsKeyDown(Key.RWin))
			modifiers |= KeyModifiers.Meta;

		return modifiers;
	}
}
