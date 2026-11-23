using System.Windows;
using System.Windows.Input;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>Raises a key press on an element the way the engine does, so a test drives the key handling of a control without real input.</summary>
internal static class TestKeyEvents
{
	/// <summary>Raises the previewed press of a key on an element, which tunnels from the root to it.</summary>
	/// <param name="target">The element that holds the focus.</param>
	/// <param name="key">The key that goes down.</param>
	/// <returns>Whether a handler took the key.</returns>
	/// <remarks>The modifiers are those of the keyboard device, which a test cannot press, so the key goes down alone.</remarks>
	public static bool RaiseKeyDown(UIElement target, Key key)
	{
		PresentationSource source = PresentationSource.FromVisual(target) ?? throw new InvalidOperationException("The element is not shown.");

		var e = new KeyEventArgs(Keyboard.PrimaryDevice, source, timestamp: 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };

		target.RaiseEvent(e);

		return e.Handled;
	}
}
