using System.Windows;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Raises the left press of a text area the way the engine does while the press tunnels, so a test drives a click
/// without a real pointer.
/// </summary>
/// <remarks>
/// The event carries no keyboard state and the position of the real pointer, so a test supplies the held modifiers
/// and the mapping from position to offset to the code under test.
/// </remarks>
internal static class TestPointerPressEvents
{
	/// <summary>Raises the previewed left-button press of the text area.</summary>
	/// <param name="textArea">The text area that receives the press.</param>
	/// <returns>Whether a handler took the press.</returns>
	public static bool RaiseLeftPress(TextArea textArea)
	{
		var e = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
		{
			RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent,
			Source = textArea,
		};

		textArea.RaiseEvent(e);
		return e.Handled;
	}

	/// <summary>Raises the previewed press of a button of the text area, which every button raises before its own event.</summary>
	/// <param name="element">The element that receives the press, such as the text area or the frame of a popup.</param>
	/// <param name="button">The button that goes down.</param>
	public static void RaisePress(UIElement element, MouseButton button = MouseButton.Left)
	{
		element.RaiseEvent(
			new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, button) { RoutedEvent = UIElement.PreviewMouseDownEvent, Source = element }
		);
	}

	/// <summary>Raises the previewed release of the left button of the text area.</summary>
	/// <param name="textArea">The text area that receives the release.</param>
	public static void RaiseRelease(TextArea textArea)
	{
		textArea.RaiseEvent(
			new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseUpEvent, Source = textArea }
		);
	}
}
