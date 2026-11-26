using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Nickelony.Toolkit.Modal.Avalonia;

public static partial class ModalPresenter
{
	private static void Present<TResult>(TopLevel? owner, object content, string? caption, ModalSession<TResult> session, ModalOptions options) =>
		Show(owner, content, caption, session, options, lifetime: Application.Current?.ApplicationLifetime);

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
		Action<Action> post = CaptureUiThread();
		bool isClosed = false;

		// The window closes when the content answers, on the thread of the window whichever thread answered, and a window
		// that the user closes first dismisses the session.
		EventHandler close = (_, _) =>
			post(() =>
			{
				if (!isClosed)
					window.Close();
			});

		session.Ended += close;

		// The host may keep a window open that the user closes, but never one whose session ended.
		window.Closing += (_, e) =>
		{
			if (!session.IsEnded && options.CanClose is { } canClose && !canClose())
				e.Cancel = true;
		};

		// An owner that closes takes its dialogs with it even when the host would keep them, because nothing could answer them.
		EventHandler? ownerClosed = (_, _) => _ = session.TryDismiss();

		if (owner is not null)
			owner.Closed += ownerClosed;

		window.Closed += (_, _) =>
		{
			isClosed = true;
			session.Ended -= close;

			if (owner is not null)
				owner.Closed -= ownerClosed;

			_ = session.TryDismiss();
		};

		window.ShowWindow(owner);
	}

	/// <summary>
	/// Returns a call that runs an action on the UI thread: at once when the caller is that thread, and later on it
	/// otherwise.
	/// </summary>
	private static Action<Action> CaptureUiThread() =>
		action =>
		{
			if (Dispatcher.UIThread.CheckAccess())
				action();
			else
				Dispatcher.UIThread.Post(action);
		};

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

		OverlayScope scope = OverlayScope.Of(topLevel);
		OverlayScope.Entry entry = scope.Enter(topLevel, behind: (topLevel as ContentControl)?.Content as InputElement, overlay);

		Action<Action> post = CaptureUiThread();
		bool isClosed = false;
		EventHandler? ended = null;
		EventHandler? ownerClosed = null;

		// Runs on the UI thread.
		void Close()
		{
			if (isClosed)
				return;

			isClosed = true;

			session.Ended -= ended;
			topLevel.Closed -= ownerClosed;

			layer.SizeChanged -= follow;
			layer.Children.Remove(overlay);

			scope.Leave(topLevel, entry);
		}

		ended = (_, _) => post(Close);

		// A top level that closes under an overlay ends the modal, because nothing else could answer it.
		ownerClosed = (_, _) => _ = session.TryDismiss();

		session.Ended += ended;
		topLevel.Closed += ownerClosed;

		layer.Children.Add(overlay);

		// The overlay gets its template when it is attached, which the layout pass below completes, so its buttons exist to take the focus.
		layer.UpdateLayout();

		overlay.FocusContent();

		options.Opened?.Invoke();

		return true;
	}

	/// <summary>Returns the element that has the focus in the owner, which the modal gives back when it closes.</summary>
	/// <remarks>An element that sits in another top level does not count.</remarks>
	internal static object? CaptureFocus(TopLevel owner)
	{
		return owner.FocusManager?.GetFocusedElement() is Visual focused && (ReferenceEquals(owner, focused) || owner.IsVisualAncestorOf(focused))
			? focused
			: null;
	}

	/// <summary>Gives the focus to an element that was captured earlier, unless it left the root or is no longer shown.</summary>
	/// <returns>Whether the element took the focus.</returns>
	internal static bool TryRestoreFocus(InputElement root, object? element)
	{
		if (element is not InputElement { IsEffectivelyVisible: true } target || (!ReferenceEquals(root, target) && !root.IsVisualAncestorOf(target)))
			return false;

		return target.Focus();
	}

	/// <summary>Moves the focus to the first control of the content behind the overlays, or to the owner when it has none.</summary>
	internal static void FocusBehind(TopLevel owner, InputElement? behind)
	{
		InputElement target = (behind is null ? null : FindFocusable(behind)) ?? owner;

		_ = target.Focus();
	}

	private static InputElement? FindFocusable(Visual root)
	{
		if (root is InputElement { Focusable: true, IsTabStop: true, IsEffectivelyEnabled: true, IsEffectivelyVisible: true } element)
			return element;

		foreach (Visual child in root.GetVisualChildren())
		{
			if (FindFocusable(child) is { } found)
				return found;
		}

		return null;
	}
}
