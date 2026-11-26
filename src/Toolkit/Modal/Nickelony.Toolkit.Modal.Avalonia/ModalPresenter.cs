using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Nickelony.Toolkit.Modal.Avalonia;

public static partial class ModalPresenter
{
	private static void Show<TResult>(TopLevel? owner, object content, string? caption, ModalSession<TResult> session, ModalOptions options)
	{
		Show(owner, content, caption, session, options, lifetime: Application.Current?.ApplicationLifetime);
	}

	/// <summary>
	/// Shows the content in the presentation that the options and the lifetime of the application choose.
	/// </summary>
	internal static void Show<TResult>(
		TopLevel? owner,
		object content,
		string? caption,
		ModalSession<TResult> session,
		ModalOptions options,
		IApplicationLifetime? lifetime
	)
	{
		TopLevel? chosenOwner = owner ?? FindOwner(lifetime);

		if (UsesOverlay(options.Presentation, chosenOwner, lifetime) && TryShowOverlay(owner: chosenOwner, content, caption, session, options, lifetime))
			return;

		ShowWindow(chosenOwner as Window, content, caption, session, options);
	}

	private static void ShowWindow<TResult>(
		Window? owner,
		object content,
		string? caption,
		ModalSession<TResult> session,
		ModalOptions options
	)
	{
		var window = new ModalWindow(content, caption, options);

		// The window closes when the content answers, and a window that the user closes first dismisses the session.
		EventHandler close = (_, _) => window.Close();

		session.Ended += close;

		window.Closed += (_, _) =>
		{
			session.Ended -= close;
			_ = session.TryDismiss();
		};

		window.ShowWindow(owner);
	}

	// A top level that is no window cannot own a dialog, and an application whose lifetime has a single view, such as one on mobile or in a browser,
	// can open no window, so any presentation shows an overlay there.
	private static bool UsesOverlay(ModalPresentationMode mode, TopLevel? owner, IApplicationLifetime? lifetime) =>
		mode == ModalPresentationMode.Overlay || (owner is not Window && (owner is not null || lifetime is ISingleViewApplicationLifetime));

	private static Window? FindOwner(IApplicationLifetime? lifetime)
	{
		if (lifetime is not IClassicDesktopStyleApplicationLifetime desktop)
			return null;

		return ChooseOwner(desktop.Windows, desktop.MainWindow);
	}

	private static TopLevel? FindSingleViewHost(IApplicationLifetime? lifetime)
	{
		if (lifetime is not ISingleViewApplicationLifetime { MainView: { } view })
			return null;

		return TopLevel.GetTopLevel(view);
	}

	private static bool IsShown(Window window) => window.IsVisible;

	private static InputElement? FindFocusable(Visual root)
	{
		foreach (Visual child in root.GetVisualChildren())
		{
			if (child is InputElement { Focusable: true, IsTabStop: true, IsEffectivelyEnabled: true, IsEffectivelyVisible: true } element)
				return element;

			if (FindFocusable(child) is { } found)
				return found;
		}

		return null;
	}

	private static bool TryShowOverlay<TResult>(
		TopLevel? owner,
		object content,
		string? caption,
		ModalSession<TResult> session,
		ModalOptions options,
		IApplicationLifetime? lifetime
	)
	{
		TopLevel? topLevel = owner ?? FindSingleViewHost(lifetime);

		if (topLevel is null || OverlayLayer.GetOverlayLayer(topLevel) is not { } layer)
			return false;

		var overlay = new ModalOverlay { Caption = caption, Content = content };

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

		// The overlay swallows the pointer and the keys, but automation reaches the content behind it, so the content is disabled while the modal shows.
		// A change of the current value leaves the binding or style of the host in place, and the host that had it disabled keeps it disabled.
		var behind = (topLevel as ContentControl)?.Content as InputElement;
		OverlayScope? scope = behind is null ? null : ScopeOf(behind);

		if (scope is not null)
		{
			if (scope.Count == 0 && behind is { IsEnabled: true })
			{
				behind.SetCurrentValue(InputElement.IsEnabledProperty, false);
				scope.DisabledBehind = true;
			}

			scope.Count++;
		}

		EventHandler? close = null;

		close = (_, _) =>
		{
			session.Ended -= close;

			layer.SizeChanged -= follow;
			layer.Children.Remove(overlay);

			if (scope is not null)
			{
				scope.Count--;

				if (scope.Count == 0 && scope.DisabledBehind)
				{
					behind?.SetCurrentValue(InputElement.IsEnabledProperty, true);
					scope.DisabledBehind = false;
				}
			}

			(previouslyFocused as IInputElement)?.Focus();
		};

		session.Ended += close;

		layer.Children.Add(overlay);

		// The overlay gets its template when it is attached, which the layout pass below completes, so its buttons exist to take the focus.
		layer.UpdateLayout();

		overlay.FocusContent();

		options.Opened?.Invoke();

		return true;
	}
}
