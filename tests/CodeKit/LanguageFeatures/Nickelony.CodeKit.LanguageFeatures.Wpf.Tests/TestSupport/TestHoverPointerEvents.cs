using System.Windows;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Raises the pointer events of a text area the way the engine does, so a test drives a hover pointer source
/// without a real pointer.
/// </summary>
/// <remarks>
/// The events carry no presentation source, so the position they report is the engine's default one; a test that needs
/// a specific offset replaces the mapping from position to offset instead.
/// </remarks>
internal static class TestHoverPointerEvents
{
	/// <summary>
	/// Raises the pointer-move event of the text area, the way the engine does when the pointer moves over it.
	/// </summary>
	/// <param name="textArea">The text area that receives the event.</param>
	/// <param name="handled">
	/// Whether the event arrives already handled, the way it does when a child of the text area consumed it.
	/// </param>
	public static void RaiseMoved(TextArea textArea, bool handled = false)
	{
		textArea.RaiseEvent(
			new MouseEventArgs(Mouse.PrimaryDevice, 0)
			{
				RoutedEvent = UIElement.PreviewMouseMoveEvent,
				Source = textArea,
				Handled = handled,
			}
		);
	}

	/// <summary>
	/// Raises the pointer-leave event of an element, the way the engine does when the pointer exits it.
	/// </summary>
	/// <param name="element">The element that receives the event, such as a text area or the frame of a popup.</param>
	public static void RaiseLeft(UIElement element) =>
		element.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseLeaveEvent, Source = element });

	/// <summary>
	/// Raises the pointer-enter event of an element, the way the engine does when the pointer enters it.
	/// </summary>
	/// <param name="element">The element that receives the event, such as the frame of a popup.</param>
	public static void RaiseEntered(UIElement element) =>
		element.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent, Source = element });
}
