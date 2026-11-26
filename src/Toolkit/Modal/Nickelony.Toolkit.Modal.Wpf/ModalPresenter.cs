using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Nickelony.Toolkit.Modal.Wpf;

public static partial class ModalPresenter
{
	/// <summary>Shows content as a modal window and blocks the caller until the window closes.</summary>
	/// <typeparam name="TResult">The type of the answer of the session.</typeparam>
	/// <param name="owner">The window the modal belongs to, or <see langword="null"/> for the active window, and without one the main window.</param>
	/// <param name="content">The content to show.</param>
	/// <param name="session">The session that the content completes. A session that has ended shows nothing and returns its result.</param>
	/// <param name="caption">The title of the window, or <see langword="null"/> for none.</param>
	/// <param name="options">How the window shows, or <see langword="null"/> for <see cref="ModalOptions.Default"/>.</param>
	/// <returns>The result of <paramref name="session"/>, which is complete when the call returns.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="content"/> or <paramref name="session"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The options select the overlay presentation or a window that is not modal.</exception>
	/// <remarks>
	/// The window opens as a modal dialog, so the call runs a nested message loop on the thread of the caller, like
	/// <see cref="System.Windows.MessageBox.Show(string)"/> does. A host that cannot block calls <c>ShowAsync</c>, which
	/// returns at once for every presentation.
	/// </remarks>
	public static TResult Show<TResult>(
		Window? owner,
		object content,
		ModalSession<TResult> session,
		string? caption = null,
		ModalOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(content);
		ArgumentNullException.ThrowIfNull(session);

		ModalOptions shown = options ?? ModalOptions.Default;

		if (shown.Presentation == ModalPresentationMode.Overlay)
			throw new InvalidOperationException("An overlay returns at once; Show blocks on a modal window.");

		if (!shown.IsModal)
			throw new InvalidOperationException("A window that is not modal returns before the answer; Show waits for a modal window.");

		if (!session.IsEnded)
			Present(owner, content, caption, session, shown, blocks: true);

		return session.Result.GetAwaiter().GetResult();
	}

	private static void Present<TResult>(Window? owner, object content, string? caption, ModalSession<TResult> session, ModalOptions options) =>
		Present(owner, content, caption, session, options, blocks: false);

	private static void Present<TResult>(
		Window? owner,
		object content,
		string? caption,
		ModalSession<TResult> session,
		ModalOptions options,
		bool blocks
	)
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

		ShowWindow(chosenOwner, content, caption, session, options, blocks);
	}

	private static void ShowWindow<TResult>(
		Window? owner,
		object content,
		string? caption,
		ModalSession<TResult> session,
		ModalOptions options,
		bool blocks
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

		window.ShowWindow(owner, blocks);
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

		OverlayScope scope = OverlayScope.Of(owner);
		OverlayScope.Entry entry = scope.Enter(owner, behind: adorned, overlay);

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

			scope.Leave(owner, entry);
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

	/// <summary>Returns the element that has the focus in the owner, which the modal gives back when it closes.</summary>
	/// <remarks>
	/// The keyboard focus is a single one for the application, so it counts only where it rests inside the owner. It rests on
	/// the window itself while no element of it has taken the focus, and a window that is not active keeps the focus as the
	/// logical focus of its focus scope, so the logical focus stands in for both.
	/// </remarks>
	internal static object? CaptureFocus(Window owner)
	{
		return Keyboard.FocusedElement is Visual keyboard && owner.IsAncestorOf(keyboard) ? keyboard : FocusManager.GetFocusedElement(owner);
	}

	/// <summary>Gives the focus to an element that was captured earlier, unless it left the root or is no longer shown.</summary>
	/// <returns>Whether the element took the focus.</returns>
	internal static bool TryRestoreFocus(UIElement root, object? element)
	{
		if (element is not UIElement { IsVisible: true } target || (!ReferenceEquals(root, target) && !root.IsAncestorOf(target)))
			return false;

		return target.Focus();
	}

	/// <summary>Moves the focus to the first control of the content behind the overlays, or to the owner when it has none.</summary>
	internal static void FocusBehind(Window owner, UIElement? behind)
	{
		UIElement target = (behind is null ? null : FindFocusable(behind)) ?? owner;

		_ = target.Focus();
	}

	private static UIElement? FindFocusable(DependencyObject root)
	{
		if (root is UIElement { Focusable: true, IsEnabled: true, IsVisible: true } element and not Control { IsTabStop: false })
			return element;

		int count = VisualTreeHelper.GetChildrenCount(root);

		for (int index = 0; index < count; index++)
		{
			if (FindFocusable(VisualTreeHelper.GetChild(root, index)) is { } found)
				return found;
		}

		return null;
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
