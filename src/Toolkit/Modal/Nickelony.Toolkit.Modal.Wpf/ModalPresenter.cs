using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Nickelony.Toolkit.Modal.Wpf;

public static partial class ModalPresenter
{
	private static void Show<TResult>(Window? owner, object content, string? caption, ModalSession<TResult> session, ModalOptions options)
	{
		Window? chosenOwner = owner ?? FindOwner(options);

		if (
			options.Presentation == ModalPresentationMode.Overlay
			&& chosenOwner is not null
			&& TryShowOverlay(owner: chosenOwner, content, caption, session, options)
		)
		{
			return;
		}

		ShowWindow(chosenOwner, content, caption, session, options);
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

		window.Closed += (_, _) =>
		{
			isClosed = true;
			session.Ended -= close;
			_ = session.TryDismiss();
		};

		window.ShowWindow(owner);
	}

	/// <summary>
	/// Returns a call that runs an action on the thread that shows the modal: at once when the caller is that thread, and
	/// later on it otherwise.
	/// </summary>
	private static Action<Action> CaptureUiThread()
	{
		Dispatcher dispatcher = Dispatcher.CurrentDispatcher;

		return action =>
		{
			if (dispatcher.CheckAccess())
				action();
			else
				_ = dispatcher.BeginInvoke(DispatcherPriority.Normal, action);
		};
	}

	// A native owner is a window of another toolkit, so it names no WPF window to search for.
	private static Window? FindOwner(ModalOptions options)
	{
		if (options.OwnerHandle != 0)
			return null;

		Application? application = Application.Current;

		if (application is null)
			return null;

		return ChooseOwner(application.Windows.Cast<Window>(), application.MainWindow);
	}

	private static bool IsShown(Window window) => window.IsLoaded;

	private static bool TryShowOverlay<TResult>(
		Window owner,
		object content,
		string? caption,
		ModalSession<TResult> session,
		ModalOptions options
	)
	{
		AdornerDecorator? decorator = FindDecorator(owner);

		if (decorator?.AdornerLayer is not { } layer || decorator.Child is not { } adorned)
			return false;

		var overlay = new ModalOverlay { Caption = caption, Content = content };
		var adorner = new ModalOverlayAdorner(adorned, overlay);

		// The keyboard focus rests on the window itself while no element of it has taken the focus, and a window that is not active keeps the focus
		// as the logical focus of its focus scope, so the logical focus stands in for both.
		IInputElement? previouslyFocused =
			Keyboard.FocusedElement is { } keyboard && !ReferenceEquals(keyboard, owner) ? keyboard : FocusManager.GetFocusedElement(owner);

		// The overlay swallows the pointer and the keys, but automation reaches the content behind it, so the content is disabled while the modal shows.
		// A change of the current value leaves the binding or style of the host in place, and the host that had it disabled keeps it disabled.
		OverlayScope scope = ScopeOf(adorned);

		if (scope.Count == 0 && adorned.IsEnabled)
		{
			adorned.SetCurrentValue(UIElement.IsEnabledProperty, false);
			scope.DisabledBehind = true;
		}

		scope.Count++;

		Action<Action> post = CaptureUiThread();
		bool isClosed = false;
		EventHandler? ended = null;
		EventHandler? ownerClosed = null;

		// Runs on the thread of the owner.
		void Close()
		{
			if (isClosed)
				return;

			isClosed = true;

			session.Ended -= ended;
			owner.Closed -= ownerClosed;

			layer.Remove(adorner);
			adorner.Detach();

			scope.Count--;

			if (scope.Count == 0 && scope.DisabledBehind)
			{
				adorned.SetCurrentValue(UIElement.IsEnabledProperty, true);
				scope.DisabledBehind = false;
			}

			// The element that had the focus before the modal gets it back, unless it left the window meanwhile.
			if (previouslyFocused is UIElement { IsVisible: true } element)
				_ = element.Focus();
		}

		ended = (_, _) => post(Close);

		// A window that closes under an overlay ends the modal, because nothing else could answer it.
		ownerClosed = (_, _) => _ = session.TryDismiss();

		session.Ended += ended;
		owner.Closed += ownerClosed;

		layer.Add(adorner);
		adorner.UpdateLayout();

		overlay.FocusContent();

		options.Opened?.Invoke();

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
