using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Nickelony.Toolkit.Modal;

namespace Nickelony.Toolkit.MessageBox.Wpf;

internal static partial class MessageBoxPresenter
{
	/// <summary>Returns the sound a box plays when it opens, or <see langword="null"/> when it plays none.</summary>
	/// <remarks>
	/// An image of the host stands for no icon, so a box with one plays the sound of no icon.
	/// </remarks>
	internal static SystemSound? ChooseSound(MessageBoxIcon icon, MessageBoxWindowOptions options)
	{
		if (!options.PlaysSound)
			return null;

		MessageBoxIcon shown = options.CustomIcon is null ? icon : MessageBoxIcon.None;

		SystemSound? ofIcon = shown switch
		{
			MessageBoxIcon.Error => SystemSounds.Hand,
			MessageBoxIcon.Question => SystemSounds.Question,
			MessageBoxIcon.Warning => SystemSounds.Exclamation,
			MessageBoxIcon.Information => SystemSounds.Asterisk,
			_ => null,
		};

		return options.SoundOverride ?? ofIcon;
	}

	private static void Show(
		Window? owner,
		MessageBoxContent content,
		string? caption,
		MessageBoxIcon icon,
		MessageBoxWindowOptions options,
		bool isModal
	)
	{
		Window? chosenOwner = owner ?? FindOwner(options);
		SystemSound? sound = ChooseSound(icon, options);

		if (
			options.Presentation == ModalPresentationMode.Overlay
			&& chosenOwner is not null
			&& TryShowOverlay(owner: chosenOwner, content, caption, sound)
		)
		{
			return;
		}

		MessageBoxWindow window = new(content, caption, options, sound);

		window.ShowWindow(chosenOwner, isModal);
	}

	// A native owner is a window of another toolkit, so it names no WPF window to search for.
	private static Window? FindOwner(MessageBoxWindowOptions options)
	{
		if (options.OwnerHandle != 0)
			return null;

		Application? application = Application.Current;

		if (application is null)
			return null;

		return MessageBoxWindow.ChooseOwner(application.Windows.Cast<Window>(), application.MainWindow);
	}

	// A system icon loads at the size of the icon area, and a path icon draws from the keys of the theme, so it needs no image.
	private static ImageSource? ResolveKindImage(MessageBoxContent content, MessageBoxIcon icon, MessageBoxWindowOptions options)
	{
		if (options.UsePathIcons)
			return null;

		return OverrideOf(icon, options) ?? MessageBoxIconInterop.LoadSystemIcon(icon, (int)content.MaxIconWidth, (int)content.MaxIconHeight);
	}

	private static bool TryShowOverlay(Window owner, MessageBoxContent content, string? caption, SystemSound? sound)
	{
		AdornerDecorator? decorator = FindDecorator(owner);

		if (decorator?.AdornerLayer is not { } layer || decorator.Child is not { } adorned)
			return false;

		var overlay = new MessageBoxOverlay { Caption = caption, Content = content };
		var adorner = new MessageBoxOverlayAdorner(adorned, overlay);

		IInputElement? previouslyFocused = Keyboard.FocusedElement;

		// The overlay swallows the pointer and the keys, but automation reaches the content behind it, so the content is disabled while the box shows.
		// A change of the current value leaves the binding or style of the host in place, and the host that had it disabled keeps it disabled.
		bool disabledBehind = adorned.IsEnabled;

		if (disabledBehind)
			adorned.SetCurrentValue(UIElement.IsEnabledProperty, false);

		content.CloseHost = () =>
		{
			layer.Remove(adorner);
			adorner.Detach();

			if (disabledBehind)
				adorned.SetCurrentValue(UIElement.IsEnabledProperty, true);

			// The element that had the focus before the box gets it back, unless it left the window meanwhile.
			if (previouslyFocused is UIElement { IsVisible: true } element)
				_ = element.Focus();
		};

		layer.Add(adorner);
		adorner.UpdateLayout();

		overlay.FocusContent();

		sound?.Play();

		return true;
	}

	private static AdornerDecorator? FindDecorator(DependencyObject root)
	{
		int count = VisualTreeHelper.GetChildrenCount(root);

		for (int index = 0; index < count; index++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, index);

			if (child is AdornerDecorator decorator)
				return decorator;

			if (FindDecorator(child) is { } found)
				return found;
		}

		return null;
	}
}
