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
	/// <see cref="GetPressedKey"/> names
	/// the key that the stroke is of, so <see cref="Key.System"/> reads as <see cref="KeyEventArgs.SystemKey"/>
	/// and <see cref="Key.DeadCharProcessed"/> as <see cref="KeyEventArgs.DeadCharProcessedKey"/>. Modifiers are read
	/// from the event's keyboard device rather than the global <see cref="Keyboard.Modifiers"/>. IME events,
	/// modifier-only key events, and keys that cannot be bound return <see langword="null"/>.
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

		Key key = e.GetPressedKey();

		if (key == Key.ImeProcessed)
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
	/// The key is the one that <see cref="GetPressedKey"/> names, so a key pressed while the accent
	/// of a dead key is pending reads with its key and its place like any other. The place comes from the scan
	/// code of the press, which WPF does not report: the reader takes it from the keyboard message that WPF is routing,
	/// and for an event that no key message started, it derives it from the virtual key under the layout
	/// of the thread. A key that an input method processed has no key of the model, so its press keeps the place alone,
	/// taken from <see cref="KeyEventArgs.ImeProcessedKey"/>, and a binding by position can still name it.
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
		Key key = e.GetPressedKey();

		KeyCode? character = key == Key.ImeProcessed ? null : KeyCodeConversion.ToKeyCode(key);
		KeyCode? position = KeyPositionReader.GetPosition(GetPlaceKey(e), message, primitives);

		return character is null && position is null ? null : new KeyPress(character, position, ReadModifiers(e.KeyboardDevice));
	}

	/// <summary>
	/// Reads the key that a press is of, which is the key of the event unless WPF replaced
	/// it with <see cref="Key.System"/> or <see cref="Key.DeadCharProcessed"/>.
	/// </summary>
	/// <param name="e">The WPF key event to read.</param>
	/// <returns>
	/// <see cref="KeyEventArgs.SystemKey"/> for <see cref="Key.System"/>,
	/// <see cref="KeyEventArgs.DeadCharProcessedKey"/> for <see cref="Key.DeadCharProcessed"/>,
	/// and <see cref="KeyEventArgs.Key"/> otherwise, <see cref="Key.ImeProcessed"/> included.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="e"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// WPF reports <see cref="Key.System"/> for a key
	/// pressed with Alt and for F10, and <see cref="Key.DeadCharProcessed"/> for every key pressed while the accent
	/// of a dead key is pending, until a key types a character. That covers the key after the dead key and the keys
	/// that type nothing, such as the function keys, the arrows and Delete. The press of the dead key itself carries
	/// its own key. A host that tests a key directly, such as an Escape that cancels a pending chord, compares this key
	/// instead of <see cref="KeyEventArgs.Key"/>.
	/// </para>
	/// <para>
	/// <see cref="Key.ImeProcessed"/> is returned as it is, because that press belongs to the input method;
	/// <see cref="ToKeyPress"/> reads its place from <see cref="KeyEventArgs.ImeProcessedKey"/>.
	/// </para>
	/// </remarks>
	public static Key GetPressedKey(this KeyEventArgs e)
	{
		ArgumentNullException.ThrowIfNull(e);

		return e.Key switch
		{
			Key.System => e.SystemKey,
			Key.DeadCharProcessed => e.DeadCharProcessedKey,
			_ => e.Key,
		};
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

	/// <summary>Reads the key whose place a press has, which is the processed key for an IME press.</summary>
	private static Key GetPlaceKey(KeyEventArgs e) => e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.GetPressedKey();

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
