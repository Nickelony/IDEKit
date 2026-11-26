using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Nickelony.Toolkit.Modal.Avalonia;

public static partial class ModalButtonBehavior
{
	/// <summary>Identifies the <c>Roles</c> attached property.</summary>
	public static readonly AttachedProperty<ModalButtonRoles> RolesProperty = AvaloniaProperty.RegisterAttached<
		Control,
		ModalButtonRoles
	>("Roles", typeof(ModalButtonBehavior), ModalButtonRoles.None);

	static ModalButtonBehavior() => RolesProperty.Changed.AddClassHandler<Button>(HandleRolesChanged);

	/// <summary>Reads the keys that a button answers.</summary>
	/// <param name="element">The button, or any control that a modal searches for roles.</param>
	/// <returns>The roles of the element; <see cref="ModalButtonRoles.None"/> by default.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
	public static ModalButtonRoles GetRoles(Control element)
	{
		ArgumentNullException.ThrowIfNull(element);
		return element.GetValue(RolesProperty);
	}

	/// <summary>Sets the keys that a button answers.</summary>
	/// <param name="element">The button.</param>
	/// <param name="value">The roles.</param>
	/// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A <see cref="Button"/> also gets <see cref="Button.IsDefault"/> and <see cref="Button.IsCancel"/> to match, so a
	/// window answers Enter and Escape through the button.
	/// </remarks>
	public static void SetRoles(Control element, ModalButtonRoles value)
	{
		ArgumentNullException.ThrowIfNull(element);
		element.SetValue(RolesProperty, value);
	}

	private static void HandleRolesChanged(Button button, AvaloniaPropertyChangedEventArgs e)
	{
		ModalButtonRoles roles = e.GetNewValue<ModalButtonRoles>();

		button.IsDefault = roles.HasFlag(ModalButtonRoles.Default);
		button.IsCancel = roles.HasFlag(ModalButtonRoles.Cancel);
	}

	/// <summary>Returns the focused element when it is a button below the root, or <see langword="null"/> otherwise.</summary>
	internal static Button? FindFocusedButton(InputElement root, object? focused) => focused is Button button && root.IsVisualAncestorOf(button) ? button : null;

	/// <summary>Raises the click of a button the way a press would, and runs the command of the button as a press does.</summary>
	/// <remarks>
	/// The click event alone does not run a command, which a button runs after it raises the event unless a handler marked the
	/// event as handled, so a button that carries its answer as a command needs the second step to answer a key.
	/// </remarks>
	internal static void Click(Button button)
	{
		var args = new RoutedEventArgs(Button.ClickEvent, button);

		button.RaiseEvent(args);

		if (!args.Handled && button.Command is { } command && command.CanExecute(button.CommandParameter))
			command.Execute(button.CommandParameter);
	}

	private static bool IsAvailable(Button button) => button.IsEffectivelyEnabled && button.IsEffectivelyVisible;

	private static IEnumerable<Button> Buttons(Visual root) => root.GetVisualDescendants().OfType<Button>();
}
