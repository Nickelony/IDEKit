using Avalonia.Input;
using Avalonia.Interactivity;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>Raises a key press on an element the way the engine does, so a test drives the key handling of a control without real input.</summary>
internal static class TestKeyEvents
{
	/// <summary>Raises the press of a key on an element, which tunnels from the root to it and bubbles back.</summary>
	/// <param name="target">The element that holds the focus.</param>
	/// <param name="key">The key that goes down.</param>
	/// <param name="modifiers">The modifier keys that the press holds.</param>
	/// <returns>Whether a handler took the key.</returns>
	public static bool RaiseKeyDown(Interactive target, Key key, KeyModifiers modifiers = KeyModifiers.None)
	{
		var e = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };

		target.RaiseEvent(e);

		return e.Handled;
	}
}
