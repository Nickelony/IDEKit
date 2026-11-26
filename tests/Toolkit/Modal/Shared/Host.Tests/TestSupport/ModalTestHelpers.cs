#if AVALONIA
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.Modal.Avalonia.Tests;

#else
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.Modal.Wpf.Tests;

#endif // AVALONIA

/// <summary>Opens, clicks and awaits the modals of the shared tests, one body for both toolkits.</summary>
internal static class ModalTestHelpers
{
	/// <summary>Creates the options of a test: a window that does not block the test unless it is asked to, in the given presentation.</summary>
	/// <param name="presentation">Where the modal shows.</param>
	/// <param name="isModal">Whether a window opens as a modal dialog, which a test drives with <see cref="RunInModalLoop"/>.</param>
	internal static ModalOptions Options(ModalPresentationMode presentation, bool isModal = false) =>
		ModalOptions.Default with
		{
			Presentation = presentation,
			IsModal = isModal,
		};

	/// <summary>Shows a test panel as a modal over a new session, and returns the task of its answer.</summary>
	/// <param name="owner">The owner of the modal.</param>
	/// <param name="presentation">Where the modal shows.</param>
	/// <param name="panel">The content that was shown, which a test clicks.</param>
	/// <param name="session">The session that the content completes.</param>
	/// <param name="dismissedResult">The result of a modal that closes before the content answers.</param>
	/// <param name="options">The options of the call, or <see langword="null"/> for the ones of <paramref name="presentation"/>.</param>
	internal static Task<string> Present(
		Window? owner,
		ModalPresentationMode presentation,
		out TestModalPanel panel,
		out ModalSession<string> session,
		string dismissedResult = "dismissed",
		ModalOptions? options = null
	)
	{
		session = new ModalSession<string>(dismissedResult);
		panel = new TestModalPanel(session);

		return Show(owner, panel, session, caption: "Confirm", options ?? Options(presentation));
	}

	/// <summary>Shows content through the presenter as the call of a host does; a session without a window station is inconclusive.</summary>
	internal static Task<TResult> Show<TResult>(
		Window? owner,
		object content,
		ModalSession<TResult> session,
		string? caption,
		ModalOptions options
	)
	{
#if AVALONIA
		return ModalPresenter.ShowAsync(owner, content, session, caption, options);
#else
		try
		{
			return ModalPresenter.ShowAsync(owner, content, session, caption, options);
		}
		catch (Win32Exception exception)
		{
			// A session without an interactive window station cannot show any window, which is the environment and not the code.
			Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
			throw;
		}
#endif // AVALONIA
	}

	/// <summary>Shows an owner window that an overlay can show in; an environment without a window station is inconclusive.</summary>
	internal static Window ShowOwner()
	{
		var owner = new Window { Width = 400, Height = 300 };

#if AVALONIA
		owner.Show();
		Dispatcher.UIThread.RunJobs();
#else
		try
		{
			owner.Show();
			owner.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { }));
		}
		catch (Win32Exception exception)
		{
			Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
			throw;
		}
#endif // AVALONIA

		return owner;
	}

	/// <summary>Lets the pending work of the dispatcher run, which includes the load of a window that is shown.</summary>
	/// <param name="window">A window of the thread that shows the modal.</param>
	internal static void Pump(Window window)
	{
#if AVALONIA
		Dispatcher.UIThread.RunJobs();
#else
		window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { }));
#endif // AVALONIA
	}

	/// <summary>
	/// Runs an action while a modal dialog that was requested is open, then lets the dialog end if the action ended its session.
	/// </summary>
	/// <param name="owner">The owner of the dialog.</param>
	/// <param name="whileOpen">
	/// The action, which must end the session of the dialog: a modal dialog of WPF keeps the dispatcher in its own loop until
	/// its window closes, and the action is the only code that runs there.
	/// </param>
	internal static void RunInModalLoop(Window owner, Action whileOpen)
	{
#if AVALONIA
		Dispatcher.UIThread.RunJobs();
		whileOpen();
#else
		_ = owner.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, whileOpen);

		Pump(owner);
#endif // AVALONIA
	}

	/// <summary>Returns the overlays that the owner window holds.</summary>
	internal static IReadOnlyList<ModalOverlay> OverlaysIn(Window owner)
	{
#if AVALONIA
		return [.. OverlayLayer.GetOverlayLayer(owner)!.Children.OfType<ModalOverlay>()];
#else
		AdornerDecorator decorator = Nickelony.Testing.WpfToolkitTestHost.FindVisualDescendants<AdornerDecorator>(owner).First();
		Adorner[] adorners = decorator.AdornerLayer.GetAdorners(decorator.Child) ?? [];

		return [.. adorners.OfType<ModalOverlayAdorner>().Select(adorner => (ModalOverlay)VisualTreeHelper.GetChild(adorner, 0))];
#endif // AVALONIA
	}

	/// <summary>
	/// Returns the window of a modal that holds the element, or <see langword="null"/> when the element is not in a window
	/// that a modal opened.
	/// </summary>
	internal static Window? WindowOf(Element element)
	{
#if AVALONIA
		return TopLevel.GetTopLevel(element) as ModalWindow;
#else
		return Window.GetWindow(element) as ModalWindow;
#endif // AVALONIA
	}

	/// <summary>Returns the root of a modal that shows the panel: its window, or else its overlay in the owner.</summary>
	internal static Element RootOf(Window owner, TestModalPanel panel) => WindowOf(panel) ?? (Element)OverlaysIn(owner).Single();

	/// <summary>
	/// Returns the element that has the focus in the window, which is the logical focus in WPF because a test window
	/// is not always active, and the window itself while it holds the keyboard focus, which no logical focus records.
	/// </summary>
	internal static object? FocusedElementOf(Window window)
	{
#if AVALONIA
		return window.FocusManager?.GetFocusedElement();
#else
		return FocusManager.GetFocusedElement(window) ?? (window.IsKeyboardFocused ? window : null);
#endif // AVALONIA
	}

	/// <summary>
	/// Raises a key press at the element the way the keyboard would, tunneling first and then bubbling,
	/// and reports whether it was handled.
	/// </summary>
	internal static bool RaiseKey(Element element, Key key)
	{
#if AVALONIA
		var args = new KeyEventArgs
		{
			RoutedEvent = InputElement.KeyDownEvent,
			Key = key,
			Source = element,
		};

		element.RaiseEvent(args);

		return args.Handled;
#else
		PresentationSource source = PresentationSource.FromVisual(element)!;

		var preview = new KeyEventArgs(keyboard: Keyboard.PrimaryDevice, inputSource: source, timestamp: 0, key)
		{
			RoutedEvent = Keyboard.PreviewKeyDownEvent,
		};

		element.RaiseEvent(preview);

		if (preview.Handled)
			return true;

		var bubble = new KeyEventArgs(keyboard: Keyboard.PrimaryDevice, inputSource: source, timestamp: 0, key)
		{
			RoutedEvent = Keyboard.KeyDownEvent,
		};

		element.RaiseEvent(bubble);

		return bubble.Handled;
#endif // AVALONIA
	}

	/// <summary>Raises the click of a button the way a press would.</summary>
	internal static void Click(Button button)
	{
#if AVALONIA
		button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
#else
		button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
#endif // AVALONIA
	}

	/// <summary>Waits for the task of a modal that answered, with the dispatcher pumped where the toolkit needs it.</summary>
	internal static T Await<T>(Task<T> task)
	{
#if AVALONIA
		Dispatcher.UIThread.RunJobs();
#endif // AVALONIA
		Assert.IsTrue(task.Wait(TimeSpan.FromSeconds(5.0)), "The modal did not answer.");

		return task.Result;
	}

	/// <summary>Reports whether the element takes input, which an ancestor that is disabled takes away.</summary>
	internal static bool IsEnabled(Element element)
	{
#if AVALONIA
		return element.IsEffectivelyEnabled;
#else
		return element.IsEnabled;
#endif // AVALONIA
	}

	/// <summary>Creates a solid brush of the given alpha, a new one on every call.</summary>
	internal static object CreateBrush(byte alpha)
	{
#if AVALONIA
		return new global::Avalonia.Media.SolidColorBrush(global::Avalonia.Media.Color.FromArgb(alpha, 0x34, 0x12, 0x56));
#else
		return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(alpha, 0x34, 0x12, 0x56));
#endif // AVALONIA
	}

	/// <summary>Reads the alpha of a solid brush.</summary>
	internal static byte AlphaOf(object? brush)
	{
#if AVALONIA
		return ((global::Avalonia.Media.ISolidColorBrush)brush!).Color.A;
#else
		return ((System.Windows.Media.SolidColorBrush)brush!).Color.A;
#endif // AVALONIA
	}
}
