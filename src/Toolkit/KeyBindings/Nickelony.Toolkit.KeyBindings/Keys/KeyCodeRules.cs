namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// The rules over <see cref="KeyCode"/> values that tell a gesture from a key and a key with a place from one without.
/// </summary>
internal static class KeyCodeRules
{
	/// <summary>
	/// Tells whether a code is a press of a mouse button or the double tap of a modifier, which is a chord
	/// of one stroke.
	/// </summary>
	internal static bool IsGesture(KeyCode key) => key is >= KeyCode.MouseLeft and <= KeyCode.MetaDoubleTap;

	/// <summary>Tells whether a code is the double tap of a modifier, which no other modifier is held for.</summary>
	internal static bool IsDoubleTap(KeyCode key) => key is >= KeyCode.ShiftDoubleTap and <= KeyCode.MetaDoubleTap;

	/// <summary>
	/// Tells whether a code names a place of the US main block that carries a printed character, or the extra key
	/// of a 102-key or 105-key keyboard, so a stroke by position can name it.
	/// </summary>
	/// <remarks>
	/// A function key, an arrow, Enter, a keypad key, a media key and a gesture are the same key on every layout,
	/// so they have no position.
	/// </remarks>
	internal static bool IsPosition(KeyCode key)
	{
		return key
			is (>= KeyCode.D0 and <= KeyCode.Z)
				or KeyCode.Semicolon
				or KeyCode.Equals
				or KeyCode.Comma
				or KeyCode.Minus
				or KeyCode.Period
				or KeyCode.Slash
				or KeyCode.Grave
				or KeyCode.LeftBracket
				or KeyCode.Backslash
				or KeyCode.RightBracket
				or KeyCode.Apostrophe
				or KeyCode.IntlBackslash;
	}

	/// <summary>
	/// Tells whether a code is a punctuation key of the position set, whose cap label depends on the layout.
	/// </summary>
	internal static bool IsPunctuation(KeyCode key) => IsPosition(key) && key is not (>= KeyCode.D0 and <= KeyCode.Z);
}
