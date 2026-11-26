#if AVALONIA
using Avalonia.Controls;
using Avalonia.Interactivity;
using FocusRoot = Avalonia.Input.InputElement;
using VisualRoot = Avalonia.Visual;

namespace Nickelony.Toolkit.Modal.Avalonia;

#else
using System.Windows;
using System.Windows.Controls;
using FocusRoot = System.Windows.UIElement;
using VisualRoot = System.Windows.DependencyObject;

namespace Nickelony.Toolkit.Modal.Wpf;

#endif // AVALONIA

/// <summary>Gives a button of any content the keys it answers, so a modal answers Enter and Escape by role.</summary>
/// <remarks>
/// <para>
/// A button of the content carries <see cref="ModalButtonRoles"/>. In a window the default and cancel buttons of the
/// window answer Enter and Escape, as the roles set <c>IsDefault</c> and <c>IsCancel</c> of the button. In an overlay,
/// which has no window to do it, the overlay clicks the focused button on Enter, or else the first enabled button with
/// the default role, and clicks the first enabled button with the cancel role on Escape.
/// </para>
/// <para>
/// A role goes on a <see cref="Button"/>. A button that is disabled or hidden answers no key.
/// </para>
/// </remarks>
public static partial class ModalButtonBehavior
{
	/// <summary>
	/// Finds the first button below the root that carries a role, which is enabled and shown, in the order of the
	/// visual tree.
	/// </summary>
	internal static Button? FindButton(VisualRoot root, ModalButtonRoles role)
	{
		foreach (Button button in Buttons(root))
		{
			if (GetRoles(button).HasFlag(role) && IsAvailable(button))
				return button;
		}

		return null;
	}

	/// <summary>Whether Enter belongs to the focused element, which a text box that accepts Return keeps for a new line.</summary>
	internal static bool KeepsEnter(object? focused) => focused is TextBox { AcceptsReturn: true };

	/// <summary>
	/// Asks the content to refresh when Enter is about to click the default button, and returns the focused button of the root.
	/// </summary>
	/// <param name="root">The window or the overlay that shows the content.</param>
	/// <param name="content">The content that was shown.</param>
	/// <param name="focused">The element that has the keyboard focus.</param>
	/// <returns>The focused button inside <paramref name="root"/>, or <see langword="null"/> when another element has the focus.</returns>
	internal static Button? NotifyAccepting(FocusRoot root, object? content, object? focused)
	{
		Button? focusedButton = FindFocusedButton(root, focused);

		// The check runs again first, because a text box tells the modal about a change after the change.
		if (focusedButton is null || GetRoles(focusedButton).HasFlag(ModalButtonRoles.Default))
			(content as IModalContent)?.OnAccepting();

		return focusedButton;
	}

	/// <summary>Raises the click of a button the way a press would.</summary>
	internal static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
