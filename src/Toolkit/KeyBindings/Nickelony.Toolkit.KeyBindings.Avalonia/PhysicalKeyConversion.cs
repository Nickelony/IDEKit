using System.Collections.Frozen;
using Avalonia.Input;

namespace Nickelony.Toolkit.KeyBindings.Avalonia;

/// <summary>
/// Converts the physical key of an Avalonia key event, which names a place of the keyboard whatever the layout,
/// to the place of the position set.
/// </summary>
/// <remarks>
/// <see cref="KeyEventArgs.PhysicalKey"/> follows the W3C codes of a browser keyboard event,
/// so the table maps each code of the main block to the key that US QWERTY has there. <see cref="PhysicalKey.None"/>,
/// which a platform that cannot tell reports, and the keys of the Brazilian and the Japanese layout
/// that no US key has, <see cref="PhysicalKey.IntlRo"/> and <see cref="PhysicalKey.IntlYen"/>, name no place.
/// </remarks>
internal static class PhysicalKeyConversion
{
	private static readonly FrozenDictionary<PhysicalKey, KeyCode> s_positions = CreatePositions();

	/// <summary>Finds the place that a physical key names.</summary>
	/// <param name="physicalKey">The physical key of a key event.</param>
	/// <returns>The place, or <see langword="null"/> when the key sits at no place of the position set.</returns>
	internal static KeyCode? ToPosition(PhysicalKey physicalKey) => s_positions.TryGetValue(physicalKey, out KeyCode position) ? position : null;

	private static FrozenDictionary<PhysicalKey, KeyCode> CreatePositions()
	{
		var positions = new Dictionary<PhysicalKey, KeyCode>
		{
			[PhysicalKey.Minus] = KeyCode.Minus,
			[PhysicalKey.Equal] = KeyCode.Equals,
			[PhysicalKey.BracketLeft] = KeyCode.LeftBracket,
			[PhysicalKey.BracketRight] = KeyCode.RightBracket,
			[PhysicalKey.Backslash] = KeyCode.Backslash,
			[PhysicalKey.Semicolon] = KeyCode.Semicolon,
			[PhysicalKey.Quote] = KeyCode.Apostrophe,
			[PhysicalKey.Backquote] = KeyCode.Grave,
			[PhysicalKey.Comma] = KeyCode.Comma,
			[PhysicalKey.Period] = KeyCode.Period,
			[PhysicalKey.Slash] = KeyCode.Slash,
			[PhysicalKey.IntlBackslash] = KeyCode.IntlBackslash,
		};

		for (int index = 0; index < 10; index++)
			positions[PhysicalKey.Digit0 + index] = KeyCode.D0 + index;

		for (int index = 0; index < 26; index++)
			positions[PhysicalKey.A + index] = KeyCode.A + index;

		return positions.ToFrozenDictionary();
	}
}
