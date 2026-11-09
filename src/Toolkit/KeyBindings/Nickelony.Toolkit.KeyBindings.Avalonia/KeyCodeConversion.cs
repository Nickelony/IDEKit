using System.Collections.Frozen;
using Avalonia.Input;

namespace Nickelony.Toolkit.KeyBindings.Avalonia;

/// <summary>
/// Converts Avalonia <see cref="Key"/> values and modifier flags to the UI-framework-neutral <see cref="KeyCode"/>
/// and <see cref="KeyModifiers"/> values.
/// </summary>
/// <remarks>
/// <include file="../../../../shared/docs/KeyCodeConversion.xml" path="doc/members/member[@name='KeyCodeConversion.Remarks']/*"/>
/// </remarks>
public static partial class KeyCodeConversion
{
	private static readonly FrozenDictionary<Key, KeyCode> s_keyToCode = KeyCodeConversionTable.s_pairs.ToFrozenDictionary(
		pair => pair.Key,
		pair => pair.Code
	);

	/// <summary>Converts an Avalonia key to the matching <see cref="KeyCode"/>.</summary>
	/// <param name="key">The Avalonia key to convert.</param>
	/// <returns>The matching key code, or <see langword="null"/> when the key cannot be the primary key of a binding.</returns>
	public static KeyCode? ToKeyCode(Key key) => s_keyToCode.TryGetValue(key, out KeyCode code) ? code : null;
}
