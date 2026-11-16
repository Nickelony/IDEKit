using Avalonia.Input;
using AvaloniaKeyModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

/// <summary>Creates Avalonia key events with a fixed key and modifier snapshot.</summary>
internal static class TestKeyEvents
{
	/// <summary>
	/// Creates a key-down event for the given key with the given modifiers reported as pressed, the place of the key,
	/// and the character that the layout types for the key under them as its symbol.
	/// </summary>
	internal static KeyEventArgs CreateKeyDown(
		Key key,
		AvaloniaKeyModifiers modifiers = AvaloniaKeyModifiers.None,
		string? keySymbol = null,
		PhysicalKey physicalKey = PhysicalKey.None
	)
	{
		return new()
		{
			Key = key,
			KeyModifiers = modifiers,
			KeySymbol = keySymbol,
			PhysicalKey = physicalKey,
		};
	}
}
