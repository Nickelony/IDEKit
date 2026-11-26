using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Nickelony.Toolkit.Modal.Wpf;

public static partial class ModalButtonBehavior
{
	/// <summary>Identifies the <c>Roles</c> attached property.</summary>
	public static readonly DependencyProperty RolesProperty = DependencyProperty.RegisterAttached(
		name: "Roles",
		propertyType: typeof(ModalButtonRoles),
		ownerType: typeof(ModalButtonBehavior),
		defaultMetadata: new PropertyMetadata(ModalButtonRoles.None, HandleRolesChanged)
	);

	/// <summary>Reads the keys that a button answers.</summary>
	/// <param name="element">The button, or any element that a modal searches for roles.</param>
	/// <returns>The roles of the element; <see cref="ModalButtonRoles.None"/> by default.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
	public static ModalButtonRoles GetRoles(DependencyObject element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return (ModalButtonRoles)element.GetValue(RolesProperty);
	}

	/// <summary>Sets the keys that a button answers.</summary>
	/// <param name="element">The button.</param>
	/// <param name="value">The roles.</param>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A <see cref="Button"/> also gets <see cref="Button.IsDefault"/> and <see cref="Button.IsCancel"/> to match, so a
	/// window answers Enter and Escape through the button.
	/// </remarks>
	public static void SetRoles(DependencyObject element, ModalButtonRoles value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(RolesProperty, value);
	}

	private static void HandleRolesChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
	{
		if (sender is not Button button)
			return;

		var roles = (ModalButtonRoles)e.NewValue;

		button.IsDefault = roles.HasFlag(ModalButtonRoles.Default);
		button.IsCancel = roles.HasFlag(ModalButtonRoles.Cancel);
	}

	/// <summary>Returns the focused element when it is a button below the root, or <see langword="null"/> otherwise.</summary>
	internal static Button? FindFocusedButton(UIElement root, object? focused) => focused is Button button && root.IsAncestorOf(button) ? button : null;

	/// <summary>Raises the click of a button the way a press would, and runs the command of the button as a press does.</summary>
	/// <remarks>
	/// The click event alone does not run a command, which a button runs after it raises the event, so a button that carries its
	/// answer as a command needs the second step to answer a key.
	/// </remarks>
	internal static void Click(Button button)
	{
		button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));

		if (button.Command is not { } command)
			return;

		object? parameter = button.CommandParameter;

		if (command is RoutedCommand routed)
		{
			IInputElement target = button.CommandTarget ?? button;

			if (routed.CanExecute(parameter, target))
				routed.Execute(parameter, target);
		}
		else if (command.CanExecute(parameter))
		{
			command.Execute(parameter);
		}
	}

	private static bool IsAvailable(Button button) => button.IsEnabled && button.IsVisible;

	private static IEnumerable<Button> Buttons(DependencyObject root)
	{
		int count = VisualTreeHelper.GetChildrenCount(root);

		for (int index = 0; index < count; index++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, index);

			if (child is Button button)
				yield return button;

			foreach (Button inner in Buttons(child))
				yield return inner;
		}
	}
}
