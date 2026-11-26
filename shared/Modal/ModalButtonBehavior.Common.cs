#if AVALONIA
using Avalonia.Controls;
using Avalonia.Interactivity;
using VisualRoot = Avalonia.Visual;

namespace Nickelony.Toolkit.Modal.Avalonia;

#else
using System.Windows;
using System.Windows.Controls;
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

	/// <summary>Raises the click of a button the way a press would.</summary>
	internal static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
