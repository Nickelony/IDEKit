#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Element = Avalonia.Controls.Control;
using IconImage = Avalonia.Media.IImage;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Element = System.Windows.FrameworkElement;
using IconImage = System.Windows.Media.ImageSource;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>Opens, clicks and awaits the message boxes of the shared tests, one body for both toolkits.</summary>
internal static class MessageBoxWindowTestHelpers
{
	/// <summary>
	/// Returns the options without the sound of the icon, so a test run stays quiet; the Avalonia window plays none.
	/// </summary>
	internal static MessageBoxWindowOptions Quiet(MessageBoxWindowOptions options)
	{
#if AVALONIA
		return options;
#else
		return options with { PlaysSound = false };
#endif // AVALONIA
	}

	/// <summary>
	/// Creates the window of a box without presenting it, with the content that the options and the icon build.
	/// </summary>
	internal static MessageBoxWindow Create(object message, string? caption, MessageBoxIcon icon, MessageBoxWindowOptions options)
	{
		MessageBoxContent content = MessageBoxPresenter.CreateContent(message, icon, options);

#if AVALONIA
		return new MessageBoxWindow(content, caption, options);
#else
		return new MessageBoxWindow(content, caption, options, sound: MessageBoxPresenter.ChooseSound(icon, options));
#endif // AVALONIA
	}

	/// <summary>Creates a quiet window with a text message and presents it as a window that does not block.</summary>
	/// <remarks>
	/// The caller closes the window. <paramref name="prepare"/> runs between the creation and the presentation,
	/// where a test adds a resource.
	/// </remarks>
	internal static MessageBoxWindow Open(
		MessageBoxWindowOptions options,
		MessageBoxButtons buttons,
		out Task<MessageBoxOutcome> outcome,
		MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.None,
		MessageBoxIcon icon = MessageBoxIcon.Question,
		object? message = null,
		Action<MessageBoxWindow>? prepare = null,
		Window? owner = null
	)
	{
		options = Quiet(options);

		MessageBoxWindow window = Create(message: message ?? "Save the changes?", caption: "Unsaved changes", icon, options);

		prepare?.Invoke(window);

		outcome = PresentAsync(window, MessageBoxButtonFactory.Create(buttons, defaultButton, labels: options.Labels), owner);

		return window;
	}

	/// <summary>
	/// Creates a quiet window with the buttons of a preset set and presents it as a window that does not block.
	/// </summary>
	internal static MessageBoxWindow Open(
		MessageBoxWindowOptions options,
		MessageBoxButtons buttons = MessageBoxButtons.YesNoCancel,
		MessageBoxIcon icon = MessageBoxIcon.Question,
		Action<MessageBoxWindow>? prepare = null,
		Window? owner = null
	)
	{
		return Open(options, buttons, outcome: out _, defaultButton: MessageBoxDefaultButton.Button1, icon, message: null, prepare, owner);
	}

	/// <summary>
	/// Gives the window its buttons and shows it as a window that does not block; an environment without a window
	/// station is inconclusive.
	/// </summary>
	internal static Task<TOutcome> PresentAsync<TOutcome>(
		MessageBoxWindow window,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		Window? owner = null
	)
		where TOutcome : struct
	{
		var completion = new TaskCompletionSource<TOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);

		((MessageBoxContent)window.Content!).SetButtons(buttons, outcome => completion.TrySetResult(outcome));

		Show(window, owner);

		return completion.Task;
	}

	/// <summary>
	/// Shows a box through the presenter as the call of a host does, without blocking, and returns the task
	/// of its answer.
	/// </summary>
	/// <param name="content">The content that the box shows, which a test reads and clicks.</param>
	internal static Task<TOutcome> PresentAsync<TOutcome>(
		Window? owner,
		MessageBoxWindowOptions options,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		out MessageBoxContent content,
		string? caption = "Unsaved changes",
		MessageBoxIcon icon = MessageBoxIcon.Question,
		MessageBoxInput? input = null
	)
		where TOutcome : struct
	{
#if AVALONIA
		return MessageBoxPresenter.PresentAsync(
			owner,
			message: "Save the changes?",
			caption,
			icon,
			buttons,
			options: Quiet(options),
			isModal: false,
			input,
			out content
		);
#else
		try
		{
			return MessageBoxPresenter.PresentAsync(
				owner,
				message: "Save the changes?",
				caption,
				icon,
				buttons,
				options: Quiet(options),
				isModal: false,
				input,
				out content
			);
		}
		catch (Win32Exception exception)
		{
			// A session without an interactive window station cannot show any window, which is the environment and not the code.
			Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
			throw;
		}
#endif // AVALONIA
	}

	/// <summary>
	/// Shows a text prompt through the presenter as the call of a host does, without blocking, and returns the task
	/// of its answer.
	/// </summary>
	/// <param name="content">The content that the box shows, which a test reads and clicks.</param>
	internal static Task<MessageBoxPromptResult> PresentPromptAsync(
		Window? owner,
		MessageBoxWindowOptions options,
		MessageBoxPromptOptions prompt,
		out MessageBoxContent content
	)
	{
#if AVALONIA
		return MessageBoxPresenter.PresentPromptAsync(
			owner,
			message: "Name of the new file:",
			caption: "New file",
			icon: MessageBoxIcon.None,
			prompt,
			options: Quiet(options),
			isModal: false,
			out content
		);
#else
		try
		{
			return MessageBoxPresenter.PresentPromptAsync(
				owner,
				message: "Name of the new file:",
				caption: "New file",
				icon: MessageBoxIcon.None,
				prompt,
				options: Quiet(options),
				isModal: false,
				out content
			);
		}
		catch (Win32Exception exception)
		{
			// A session without an interactive window station cannot show any window, which is the environment and not the code.
			Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
			throw;
		}
#endif // AVALONIA
	}

	/// <summary>
	/// Returns the element that has the focus in the window, which is the logical focus in WPF because a test window
	/// is not always active.
	/// </summary>
	internal static object? FocusedElementOf(Window window)
	{
#if AVALONIA
		return window.FocusManager?.GetFocusedElement();
#else
		return FocusManager.GetFocusedElement(window);
#endif // AVALONIA
	}

	/// <summary>
	/// Sets the text of a text box and lets the box that watches the text hear the change, which Avalonia raises
	/// after the call.
	/// </summary>
	internal static void SetText(TextBox box, string text)
	{
		box.Text = text;

#if AVALONIA
		Dispatcher.UIThread.RunJobs();
#endif // AVALONIA
	}

	/// <summary>
	/// Finds the first descendant of a type below an element of the box, which a test reads without knowing
	/// its template.
	/// </summary>
	internal static T? Descendant<T>(Element root)
		where T : Element
	{
#if AVALONIA
		return root.GetVisualDescendants().OfType<T>().FirstOrDefault();
#else
		return Nickelony.Testing.WpfToolkitTestHost.FindVisualDescendants<T>(root).FirstOrDefault();
#endif // AVALONIA
	}

	/// <summary>
	/// Shows an owner window that an overlay box can show in; an environment without a window station is inconclusive.
	/// </summary>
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

	/// <summary>Finds the overlay that holds the content, once the layer has laid it out.</summary>
	internal static MessageBoxOverlay? OverlayOf(MessageBoxContent content)
	{
#if AVALONIA
		return content.FindAncestorOfType<MessageBoxOverlay>();
#else
		DependencyObject? current = content;

		while (current is not null and not MessageBoxOverlay)
			current = VisualTreeHelper.GetParent(current);

		return current as MessageBoxOverlay;
#endif // AVALONIA
	}

	/// <summary>Returns the overlays that the owner window holds.</summary>
	internal static IReadOnlyList<MessageBoxOverlay> OverlaysIn(Window owner)
	{
#if AVALONIA
		return [.. OverlayLayer.GetOverlayLayer(owner)!.Children.OfType<MessageBoxOverlay>()];
#else
		AdornerDecorator decorator = Nickelony.Testing.WpfToolkitTestHost.FindVisualDescendants<AdornerDecorator>(owner).First();
		Adorner[] adorners = decorator.AdornerLayer.GetAdorners(decorator.Child) ?? [];

		return [.. adorners.OfType<MessageBoxOverlayAdorner>().Select(adorner => (MessageBoxOverlay)VisualTreeHelper.GetChild(adorner, 0))];
#endif // AVALONIA
	}

	/// <summary>
	/// Returns the window that holds the content, or <see langword="null"/> when the content is not in a window
	/// of its own.
	/// </summary>
	internal static MessageBoxWindow? WindowOf(MessageBoxContent content)
	{
#if AVALONIA
		return TopLevel.GetTopLevel(content) as MessageBoxWindow;
#else
		return Window.GetWindow(content) as MessageBoxWindow;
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

	/// <summary>
	/// Waits for the task of a box that answered, with the dispatcher pumped where the toolkit needs it.
	/// </summary>
	internal static T Await<T>(Task<T> task)
	{
#if AVALONIA
		Dispatcher.UIThread.RunJobs();
#endif // AVALONIA
		Assert.IsTrue(task.Wait(TimeSpan.FromSeconds(5.0)), "The box did not answer.");

		return task.Result;
	}

	/// <summary>Returns the text of a preset button.</summary>
	internal static string CaptionOf(Button button) => (string)button.Content!;

	/// <summary>
	/// Shows a box through the <c>ShowAsync</c> call a host makes, reads a value from the open window
	/// and closes it, and returns the value and the outcome of the box.
	/// </summary>
	/// <remarks>
	/// A WPF box is modal, so the read runs on the dispatcher inside the call of <paramref name="show"/>.
	/// An Avalonia box returns at once, so the read runs after the call. Either way the owner holds the box
	/// in its owned windows.
	/// </remarks>
	internal static (T Value, TOutcome Outcome) ShowAndRead<T, TOutcome>(Func<Window, Task<TOutcome>> show, Func<MessageBoxWindow, T> read)
		where TOutcome : struct
	{
		var owner = new Window();

		try
		{
			owner.Show();

			T value = default!;

			MessageBoxWindow Find() => owner.OwnedWindows.OfType<MessageBoxWindow>().Single();

#if AVALONIA
			Task<TOutcome> task = show(owner);
			MessageBoxWindow box = Find();

			value = read(box);
			box.Close();
#else
			owner.Dispatcher.BeginInvoke(
				System.Windows.Threading.DispatcherPriority.Background,

				() =>
				{
					MessageBoxWindow box = Find();

					value = read(box);
					box.Close();
				}
			);

			Task<TOutcome> task = show(owner);
#endif // AVALONIA

			return (value, Await(task));
		}
		finally
		{
			owner.Close();
		}
	}

	/// <summary>Creates a one-pixel image, a new one on every call.</summary>
	internal static IconImage CreateImage()
	{
#if AVALONIA
		return new WriteableBitmap(
			size: new PixelSize(1, 1),
			dpi: new Vector(96.0, 96.0),
			format: PixelFormat.Bgra8888,
			alphaFormat: AlphaFormat.Premul
		);
#else
		var image = BitmapSource.Create(
			pixelWidth: 1,
			pixelHeight: 1,
			dpiX: 96.0,
			dpiY: 96.0,
			pixelFormat: PixelFormats.Bgra32,
			palette: null,
			pixels: new byte[4],
			stride: 4
		);

		image.Freeze();

		return image;
#endif // AVALONIA
	}

	/// <summary>Creates a style for the window, a new one on every call.</summary>
	internal static Style CreateWindowStyle()
	{
#if AVALONIA
		return new Style(selector => selector.OfType<Window>());
#else
		return new Style(typeof(Window));
#endif // AVALONIA
	}

	/// <summary>Creates a style for a button, a new one on every call.</summary>
	internal static Style CreateButtonStyle()
	{
#if AVALONIA
		return new Style(selector => selector.OfType<Button>());
#else
		return new Style(typeof(Button));
#endif // AVALONIA
	}

	private static void Show(MessageBoxWindow window, Window? owner)
	{
#if AVALONIA
		window.ShowWindow(owner, isModal: false);
#else
		try
		{
			window.ShowWindow(owner, isModal: false);
		}
		catch (Win32Exception exception)
		{
			// A session without an interactive window station cannot show any window, which is the environment and not the code.
			Assert.Inconclusive($"The WPF window test requires an interactive window station: {exception.Message}");
			throw;
		}
#endif // AVALONIA
	}
}
