using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Provides the WPF half of the helpers that the shared hover tests use to read and activate the quick-fix row.
/// </summary>
internal static class HoverQuickFixTestHelpers
{
	/// <summary>
	/// Reads the text that the popup announces for its content, which includes the row once it joined.
	/// </summary>
	/// <param name="content">The content of the popup.</param>
	/// <returns>The text of the content.</returns>
	internal static string TextOf(object? content) => AutomationText.Of(content);

	/// <summary>Activates the link of the quick-fix row the way a click on it does.</summary>
	/// <param name="content">The content of the popup, which holds the link.</param>
	internal static void ActivateRow(object? content)
	{
		Hyperlink link = FindHyperlink(content) ?? throw new InvalidOperationException("The content holds no hyperlink.");
		link.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent, link));
	}

	/// <summary>
	/// Clicks the link of the quick-fix row the way a pointer does: the press, which moves the keyboard focus to a
	/// focusable hyperlink, the release, and the click that the hyperlink raises after them.
	/// </summary>
	/// <param name="content">The content of the popup, which holds the link.</param>
	/// <remarks>
	/// A press that a test raises reports the button as released, so the hyperlink does not raise the click by itself,
	/// and the helper raises it.
	/// </remarks>
	internal static void ClickRow(object? content)
	{
		Hyperlink link = PressRowLink(content);

		link.RaiseEvent(
			new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = link }
		);

		link.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent, link));
	}

	/// <summary>Raises the press of the left button on the link of the quick-fix row.</summary>
	/// <param name="content">The content of the popup, which holds the link.</param>
	internal static void PressRow(object? content) => PressRowLink(content);

	private static Hyperlink PressRowLink(object? content)
	{
		Hyperlink link = FindHyperlink(content) ?? throw new InvalidOperationException("The content holds no hyperlink.");

		link.RaiseEvent(
			new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent, Source = link }
		);

		return link;
	}

	/// <summary>Returns whether the link of the quick-fix row can take the keyboard focus.</summary>
	/// <param name="content">The content of the popup, which holds the link.</param>
	/// <returns><see langword="true"/> when the link is focusable; otherwise, <see langword="false"/>.</returns>
	internal static bool IsRowFocusable(object? content) =>
		(FindHyperlink(content) ?? throw new InvalidOperationException("The content holds no hyperlink.")).Focusable;

	/// <summary>Returns the color of the text of the link of the quick-fix row.</summary>
	/// <param name="content">The content of the popup, which holds the link.</param>
	/// <returns>The brush of the link.</returns>
	internal static object? LinkForegroundOf(object? content) =>
		(FindHyperlink(content) ?? throw new InvalidOperationException("The content holds no hyperlink.")).Foreground;

	private static Hyperlink? FindHyperlink(object? node)
	{
		if (node is Hyperlink link)
			return link;

		if (node is DependencyObject element)
		{
			foreach (object child in LogicalTreeHelper.GetChildren(element))
			{
				if (FindHyperlink(child) is { } found)
					return found;
			}
		}

		return null;
	}
}
