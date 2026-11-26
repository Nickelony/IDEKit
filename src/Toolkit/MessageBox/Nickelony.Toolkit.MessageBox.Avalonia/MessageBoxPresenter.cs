using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Nickelony.Toolkit.Modal;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

internal static partial class MessageBoxPresenter
{
	private static void Show(
		TopLevel? owner,
		MessageBoxContent content,
		string? caption,
		MessageBoxIcon icon,
		MessageBoxWindowOptions options,
		bool isModal
	)
	{
		Show(owner, content, caption, options, isModal, lifetime: Application.Current?.ApplicationLifetime);
	}

	/// <summary>
	/// Shows the content in the presentation that the options and the lifetime of the application choose.
	/// </summary>
	internal static void Show(
		TopLevel? owner,
		MessageBoxContent content,
		string? caption,
		MessageBoxWindowOptions options,
		bool isModal,
		IApplicationLifetime? lifetime
	)
	{
		TopLevel? chosenOwner = owner ?? FindOwner(lifetime);

		if (UsesOverlay(options.Presentation, chosenOwner, lifetime) && TryShowOverlay(owner: chosenOwner, content, caption, lifetime))
			return;

		new MessageBoxWindow(content, caption, options).ShowWindow(chosenOwner as Window, isModal);
	}

	// A top level that is no window cannot own a dialog, and an application whose lifetime has a single view, such as one on mobile or in a browser,
	// can open no window, so any presentation shows an overlay there.
	private static bool UsesOverlay(ModalPresentationMode mode, TopLevel? owner, IApplicationLifetime? lifetime) =>
		mode == ModalPresentationMode.Overlay || (owner is not Window && (owner is not null || lifetime is ISingleViewApplicationLifetime));

	private static Window? FindOwner(IApplicationLifetime? lifetime)
	{
		if (lifetime is not IClassicDesktopStyleApplicationLifetime desktop)
			return null;

		return MessageBoxWindow.ChooseOwner(desktop.Windows, desktop.MainWindow);
	}

	private static TopLevel? FindSingleViewHost(IApplicationLifetime? lifetime)
	{
		if (lifetime is not ISingleViewApplicationLifetime { MainView: { } view })
			return null;

		return TopLevel.GetTopLevel(view);
	}

	// Avalonia has no system icons, so only an override replaces the glyph.
	private static IImage? ResolveKindImage(MessageBoxContent content, MessageBoxIcon icon, MessageBoxWindowOptions options) =>
		OverrideOf(icon, options);

	private static bool TryShowOverlay(TopLevel? owner, MessageBoxContent content, string? caption, IApplicationLifetime? lifetime)
	{
		TopLevel? topLevel = owner ?? FindSingleViewHost(lifetime);

		if (topLevel is null || OverlayLayer.GetOverlayLayer(topLevel) is not { } layer)
			return false;

		var overlay = new MessageBoxOverlay { Caption = caption, Content = content };

		// The overlay layer arranges a child at its own size, so the overlay follows the size of the layer to cover the window.
		void Cover(Rect bounds)
		{
			overlay.Width = bounds.Width;
			overlay.Height = bounds.Height;
		}

		EventHandler<SizeChangedEventArgs> follow = (_, _) => Cover(layer.Bounds);
		layer.SizeChanged += follow;
		Cover(layer.Bounds);
		object? previouslyFocused = topLevel.FocusManager?.GetFocusedElement();

		// The overlay swallows the pointer and the keys, but automation reaches the content behind it, so the content is disabled while the box shows.
		// A change of the current value leaves the binding or style of the host in place, and the host that had it disabled keeps it disabled.
		var behind = (topLevel as ContentControl)?.Content as InputElement;
		bool disabledBehind = false;

		if (behind is { IsEnabled: true })
		{
			behind.SetCurrentValue(InputElement.IsEnabledProperty, false);
			disabledBehind = true;
		}

		content.CloseHost = () =>
		{
			layer.SizeChanged -= follow;
			layer.Children.Remove(overlay);

			if (disabledBehind)
				behind?.SetCurrentValue(InputElement.IsEnabledProperty, true);

			(previouslyFocused as IInputElement)?.Focus();
		};

		layer.Children.Add(overlay);

		// The overlay gets its template when it is attached, which the layout pass below completes, so its buttons exist to take the focus.
		layer.UpdateLayout();

		overlay.FocusContent();

		return true;
	}
}
