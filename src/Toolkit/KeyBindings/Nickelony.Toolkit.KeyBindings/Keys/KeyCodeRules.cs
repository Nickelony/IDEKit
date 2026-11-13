namespace Nickelony.Toolkit.KeyBindings;

/// <summary>The rules over <see cref="KeyCode"/> values that tell a gesture from a key.</summary>
internal static class KeyCodeRules
{
	/// <summary>Tells whether a code is a press of a mouse button or the double tap of a modifier, which is a chord of one stroke.</summary>
	internal static bool IsGesture(KeyCode key) => key is >= KeyCode.MouseLeft and <= KeyCode.MetaDoubleTap;

	/// <summary>Tells whether a code is the double tap of a modifier, which no other modifier is held for.</summary>
	internal static bool IsDoubleTap(KeyCode key) => key is >= KeyCode.ShiftDoubleTap and <= KeyCode.MetaDoubleTap;
}
