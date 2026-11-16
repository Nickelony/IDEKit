namespace Nickelony.Toolkit.KeyBindings.Testing;

/// <summary>
/// Builds the keyboard layouts that the key position tests simulate, so a test needs no operating system to press
/// a place under a layout.
/// </summary>
/// <remarks>
/// Each layout lists the key that the platform reports for every place of the position set. A place that a layout
/// does not move holds its own key.
/// </remarks>
internal static class TestKeyLayouts
{
	/// <summary>US QWERTY: every place holds its own key.</summary>
	internal static KeyLayout Qwerty => KeyLayout.UsQwerty;

	/// <summary>
	/// French AZERTY: the places of <c>A</c> and <c>Q</c> swap, as do those of <c>Z</c> and <c>W</c>,
	/// and <c>M</c> moves to the place of the semicolon.
	/// </summary>
	internal static KeyLayout Azerty { get; } =
		Create(
			keysByPosition: new()
			{
				[KeyCode.Q] = KeyCode.A,
				[KeyCode.A] = KeyCode.Q,
				[KeyCode.W] = KeyCode.Z,
				[KeyCode.Z] = KeyCode.W,
				[KeyCode.Semicolon] = KeyCode.M,
			}
		);

	/// <summary>German QWERTZ: the places of <c>Y</c> and <c>Z</c> swap.</summary>
	internal static KeyLayout Qwertz { get; } = Create(keysByPosition: new() { [KeyCode.Y] = KeyCode.Z, [KeyCode.Z] = KeyCode.Y });

	/// <summary>
	/// German QWERTZ with the caps of its punctuation keys: the key at the place of <see cref="KeyCode.Grave"/>
	/// is the one the platform calls <see cref="KeyCode.Backslash"/> and its cap says <c>^</c>, and the key
	/// at the place of <see cref="KeyCode.Backslash"/> is the one the platform calls <see cref="KeyCode.Slash"/>
	/// and its cap says <c>#</c>.
	/// </summary>
	internal static KeyLayout German { get; } =
		Create(
			keysByPosition: new()
			{
				[KeyCode.Y] = KeyCode.Z,
				[KeyCode.Z] = KeyCode.Y,
				[KeyCode.Grave] = KeyCode.Backslash,
				[KeyCode.Backslash] = KeyCode.Slash,
			},

			labelsByKey: new() { [KeyCode.Backslash] = "^", [KeyCode.Slash] = "#" }
		);

	/// <summary>A layout in which two places give one key, which an unusual keyboard may do.</summary>
	internal static KeyLayout TwoPlacesOneKey { get; } = Create(keysByPosition: new() { [KeyCode.Q] = KeyCode.A, [KeyCode.A] = KeyCode.A });

	/// <summary>
	/// Creates a layout that holds the given keys and gives every other place of the position set its own key.
	/// </summary>
	internal static KeyLayout Create(Dictionary<KeyCode, KeyCode>? keysByPosition = null, Dictionary<KeyCode, string>? labelsByKey = null)
	{
		var keys = new Dictionary<KeyCode, KeyCode>();

		foreach (KeyCode key in Enum.GetValues<KeyCode>())
		{
			if (IsPlace(key))
				keys[key] = key;
		}

		foreach ((KeyCode position, KeyCode key) in keysByPosition ?? [])
			keys[position] = key;

		return new KeyLayout(keys, labelsByKey ?? []);
	}

	/// <summary>The places of the position set, which the key position design lists.</summary>
	internal static bool IsPlace(KeyCode key)
	{
		return key
			is (>= KeyCode.D0 and <= KeyCode.Z)
				or KeyCode.Minus
				or KeyCode.Equals
				or KeyCode.LeftBracket
				or KeyCode.RightBracket
				or KeyCode.Backslash
				or KeyCode.Semicolon
				or KeyCode.Apostrophe
				or KeyCode.Grave
				or KeyCode.Comma
				or KeyCode.Period
				or KeyCode.Slash
				or KeyCode.IntlBackslash;
	}
}
